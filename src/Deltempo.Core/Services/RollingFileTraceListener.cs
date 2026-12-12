using System.Diagnostics;
using System.IO;
using System.Text;
using WinTempCleaner.Core.Diagnostics;

namespace WinTempCleaner.Services;

/// <summary>
/// Trace listener writing to a size-rolled local file so the diagnostic traces
/// emitted across the core are visible in released builds (previously they were
/// Debug-only). Local file only — no network activity, preserving the
/// zero-telemetry promise.
/// </summary>
internal sealed class RollingFileTraceListener : TextWriterTraceListener
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private const int MaxBackups = 3;

    private readonly object _gate = new();
    private readonly string _path;
    private long _bytesWritten;

    /// <summary>
    /// Creates the listener (rolling if needed), or returns null when the log
    /// location is unavailable — diagnostics must never break startup.
    /// </summary>
    public static RollingFileTraceListener? TryCreate(string path)
    {
        try
        {
            // Refuse to create/append through a planted junction or symlink anywhere
            // along the path: this listener runs in the elevated GUI process.
            if (WinTempCleaner.Core.Safety.PathSecurity.HasReparsePointComponent(path)) return null;

            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            RollIfNeeded(path);
            return new RollingFileTraceListener(path);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Diagnostics] File trace listener unavailable: {ex.Message}");
            return null;
        }
    }

    private RollingFileTraceListener(string path)
        : base(new StreamWriter(path, append: true, Encoding.UTF8) { AutoFlush = true })
    {
        _path = path;
        try { _bytesWritten = new FileInfo(path).Length; } catch { _bytesWritten = 0; }
    }

    private static void RollIfNeeded(string path)
    {
        var fi = new FileInfo(path);
        if (!fi.Exists || fi.Length < MaxBytes) return;

        // deltempo.log -> deltempo.1.log -> deltempo.2.log -> deltempo.3.log (delete)
        string oldest = Path.ChangeExtension(path, $".{MaxBackups}.log");
        if (File.Exists(oldest)) File.Delete(oldest);

        for (int i = MaxBackups - 1; i >= 1; i--)
        {
            string source = Path.ChangeExtension(path, $".{i}.log");
            if (File.Exists(source))
            {
                File.Move(source, Path.ChangeExtension(path, $".{i + 1}.log"));
            }
        }

        File.Move(path, Path.ChangeExtension(path, ".1.log"));
    }

    public override void Write(string? message)
    {
        // The rolling trace log must honor the same controls as the NDJSON stream:
        // when diagnostics are disabled it records nothing, and what it does record
        // passes through the central redactor.
        if (!LiveDiagnostics.IsEnabled) return;

        lock (_gate)
        {
            string line = $"{DateTime.UtcNow:O} {LiveDiagnostics.Redact(message ?? string.Empty)}";
            base.Write(line);
            TrackBytesAndRoll(line.Length);
        }
    }

    public override void WriteLine(string? message)
    {
        if (!LiveDiagnostics.IsEnabled) return;

        lock (_gate)
        {
            string line = $"{DateTime.UtcNow:O} {LiveDiagnostics.Redact(message ?? string.Empty)}";
            base.WriteLine(line);
            TrackBytesAndRoll(line.Length + Environment.NewLine.Length);
        }
    }

    /// <summary>
    /// Rolls the log when this session's writes push it past the cap. Previously
    /// RollIfNeeded ran only once at startup, so deltempo.log grew without bound for
    /// the lifetime of a long-running process. Char count is a conservative proxy for
    /// bytes (UTF-8 is &lt;= 3 bytes/char for BMP text; the margin absorbs it, and the
    /// startup roll re-checks the true file size on every launch). Caller holds _gate.
    /// </summary>
    private void TrackBytesAndRoll(long approxBytes)
    {
        _bytesWritten += approxBytes;
        if (_bytesWritten < MaxBytes)
        {
            return;
        }

        try
        {
            Writer?.Flush();
            Writer?.Dispose();
            RollIfNeeded(_path);
            Writer = new StreamWriter(_path, append: true, Encoding.UTF8) { AutoFlush = true };
            _bytesWritten = 0;
        }
        catch
        {
            // Rolling must never break the trace path: reopen in append mode if the
            // swap failed halfway, else drop to Null so writes stop throwing.
            try
            {
                Writer = new StreamWriter(_path, append: true, Encoding.UTF8) { AutoFlush = true };
            }
            catch
            {
                Writer = TextWriter.Null;
            }

            _bytesWritten = 0;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (_gate)
            {
                Writer?.Flush();
            }
        }

        base.Dispose(disposing);
    }
}
