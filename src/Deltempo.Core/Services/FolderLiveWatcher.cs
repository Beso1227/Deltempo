using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WinTempCleaner.Services;

/// <summary>One path's recent write activity, as measured by the watcher.</summary>
public sealed class FolderWriteActivity
{
    public string RelativePath { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;

    /// <summary>Bytes of positive growth observed inside the window.</summary>
    public long BytesWritten { get; set; }

    public DateTime LastActivityUtc { get; set; }
    public int EventCount { get; set; }
}

/// <summary>
/// Watches one folder tree for writes and ranks the busiest paths
/// by observed growth. Growth is estimated from successive file
/// sizes, so it is labeled activity, never an exact byte account —
/// and if the OS watcher buffer overflows, <see cref="IsUnreliable"/>
/// says so instead of presenting a partial feed as complete.
/// </summary>
public sealed class FolderLiveWatcher : IDisposable
{
    private sealed class WriterState
    {
        public string FullPath { get; set; } = string.Empty;
        public long LastSize { get; set; } = -1;
        public long BytesWritten { get; set; }
        public DateTime LastActivityUtc { get; set; }
        public int EventCount { get; set; }
    }

    private const int MaxTrackedWriters = 10_000;

    private readonly object _lock = new();
    private readonly Dictionary<string, WriterState> _writers = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _root;
    private readonly FileSystemWatcher _watcher;
    private bool _disposed;

    public FolderLiveWatcher(string rootPath)
    {
        _root = Path.GetFullPath(rootPath);
        _watcher = new FileSystemWatcher(_root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
        };
        _watcher.Changed += (_, e) => Record(e.FullPath);
        _watcher.Created += (_, e) => Record(e.FullPath);
        _watcher.Deleted += (_, e) => RecordDeletion(e.FullPath);
        _watcher.Renamed += (_, e) =>
        {
            RecordDeletion(e.OldFullPath, moveStateFrom: e.OldFullPath);
            Record(e.FullPath);
        };
        _watcher.Error += (_, _) => IsUnreliable = true;
    }

    /// <summary>True once the OS reports it dropped events (buffer overflow).</summary>
    public bool IsUnreliable { get; private set; }

    public void Start()
    {
        _watcher.EnableRaisingEvents = true;
    }

    public void Stop()
    {
        _watcher.EnableRaisingEvents = false;
    }

    /// <summary>Busiest paths by observed growth inside the window, busiest first.</summary>
    public List<FolderWriteActivity> GetTopWriters(TimeSpan window, int maxResults = 5)
    {
        DateTime cutoff = DateTime.UtcNow - window;
        lock (_lock)
        {
            foreach (string key in _writers.Where(kv => kv.Value.LastActivityUtc < cutoff).Select(kv => kv.Key).ToList())
            {
                _writers.Remove(key);
            }

            return _writers.Values
                .OrderByDescending(w => w.BytesWritten)
                .ThenBy(w => w.FullPath, StringComparer.OrdinalIgnoreCase)
                .Take(maxResults)
                .Select(w => new FolderWriteActivity
                {
                    RelativePath = Path.GetRelativePath(_root, w.FullPath),
                    FullPath = w.FullPath,
                    BytesWritten = w.BytesWritten,
                    LastActivityUtc = w.LastActivityUtc,
                    EventCount = w.EventCount,
                })
                .ToList();
        }
    }

    /// <summary>True when anything was recorded after the given moment.</summary>
    public bool HasActivitySince(DateTime utc)
    {
        lock (_lock)
        {
            return _writers.Values.Any(w => w.LastActivityUtc > utc);
        }
    }

    /// <summary>Newest recorded activity, or null when nothing was ever seen.</summary>
    public DateTime? LastActivityUtc
    {
        get
        {
            lock (_lock)
            {
                return _writers.Count == 0 ? null : _writers.Values.Max(w => w.LastActivityUtc);
            }
        }
    }

    private void Record(string fullPath)
    {
        long size = -1;
        try
        {
            var info = new FileInfo(fullPath);
            if (info.Exists && (info.Attributes & FileAttributes.Directory) == 0)
            {
                size = info.Length;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Mid-write files can briefly refuse stats; the next event re-measures.
        }

        lock (_lock)
        {
            if (!_writers.TryGetValue(fullPath, out var state))
            {
                // Hard cap: a busy tree watched without polling GetTopWriters (the only
                // other eviction point) grew this dictionary without bound.
                if (_writers.Count >= MaxTrackedWriters)
                {
                    foreach (string stale in _writers
                        .OrderBy(kv => kv.Value.LastActivityUtc)
                        .Take(_writers.Count - MaxTrackedWriters + 1000)
                        .Select(kv => kv.Key)
                        .ToList())
                    {
                        _writers.Remove(stale);
                    }
                }

                state = new WriterState { FullPath = fullPath };
                _writers[fullPath] = state;
            }

            if (size >= 0 && state.LastSize >= 0 && size > state.LastSize)
            {
                state.BytesWritten += size - state.LastSize;
            }

            if (size >= 0)
            {
                state.LastSize = size;
            }

            state.LastActivityUtc = DateTime.UtcNow;
            state.EventCount++;
        }
    }

    private void RecordDeletion(string fullPath, string? moveStateFrom = null)
    {
        lock (_lock)
        {
            if (moveStateFrom != null &&
                _writers.Remove(moveStateFrom, out var moved) &&
                !_writers.ContainsKey(fullPath))
            {
                moved.FullPath = fullPath;
                _writers[fullPath] = moved;
            }
            else if (moveStateFrom == null)
            {
                _writers.Remove(fullPath);
            }

            if (moveStateFrom == null)
            {
                return;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _watcher.Dispose();
        GC.SuppressFinalize(this);
    }
}
