using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WinTempCleaner.Services;

using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Safety;

namespace WinTempCleaner.Core.Diagnostics;

/// <summary>
/// Local, structured NDJSON diagnostics stream. One event carries a process-wide session id,
/// an optional operation id, timing and outcome, so a single click can be traced from the UI
/// through the planner, safety decisions and the executor.
///
/// Local file only, no network, no user identifiers, no file contents. Secrets and home paths
/// are redacted centrally in the sink, so a new call site cannot leak a credential by accident.
/// The user can turn the stream off in Settings; diagnostics must never break the app.
/// </summary>
public static class LiveDiagnostics
{
    private const string PathVariable = "DELTEMPO_DEV_LOG_PATH";
    private const long MaxBytes = 2 * 1024 * 1024;
    private const int MaxBackups = 3;

    private static readonly object Gate = new();
    private static StreamWriter? _writer;
    private static string? _writerPath;
    private static readonly string SessionId = Guid.NewGuid().ToString("N");
    private static readonly AsyncLocal<string?> CurrentOperation = new();

    // The optional quote after the label catches JSON shapes (`"apiKey":"…"`) where the
    // closing quote sits between label and separator and the pattern otherwise never matches.
    private static readonly Regex SecretAssignment = new(
        @"(?i)(api[_-]?key|token|secret|password|authorization)""?\s*[:=]\s*(""[^""]*""|[^,\s}]+)",
        RegexOptions.Compiled);

    // Bare provider keys in free text (no label to anchor on): GitHub PATs, Groq, xAI.
    private static readonly Regex BareProviderToken = new(
        @"\b(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{16,}\b|\bgithub_pat_[A-Za-z0-9_]{16,}\b|\bgsk_[A-Za-z0-9]{16,}\b|\bxai-[A-Za-z0-9]{16,}\b",
        RegexOptions.Compiled);
    private static readonly Regex BearerToken = new(
        @"(?i)\bBearer\s+[A-Za-z0-9._\-]+",
        RegexOptions.Compiled);
    private static readonly Regex ApiToken = new(
        @"\bsk-[A-Za-z0-9._\-]{8,}",
        RegexOptions.Compiled);
    private static readonly Regex QueryKeyToken = new(
        @"(?i)([?&]key=)[^&\s""']+",
        RegexOptions.Compiled);
    private static readonly Regex GoogleApiKey = new(
        @"\bAIza[A-Za-z0-9_\-]{10,}",
        RegexOptions.Compiled);
    private static readonly Regex OtherUserProfile = new(
        @"(?i)([A-Z]:\\Users\\)[^\\/\s""]+",
        RegexOptions.Compiled);
    private static readonly Regex OtherUserProfileEscaped = new(
        @"(?i)([A-Z]:\\\\Users\\\\)[^\\/\s""]+",
        RegexOptions.Compiled);

    private static readonly Regex OtherUserProfileUnc = new(
        @"(?i)(\\\\[^""\s]+?\\Users\\)[^\\/\s""]+",
        RegexOptions.Compiled);

    /// <summary>
    /// True unless the user disabled diagnostics in Settings. A failure to read settings
    /// fails open: a broken preferences file must not silently erase the debug stream.
    /// </summary>
    public static bool IsEnabled
    {
        get
        {
            try { return SettingsService.Current.DiagnosticLoggingEnabled; }
            catch { return true; }
        }
    }

    public static string LogPath =>
        Environment.GetEnvironmentVariable(PathVariable) is { Length: > 0 } overridePath
            ? overridePath
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Deltempo", "logs", "deltempo-live.ndjson");

    /// <summary>Directory holding the diagnostics files, for the "open log folder" action.</summary>
    public static string LogDirectory => Path.GetDirectoryName(LogPath) ?? Path.GetTempPath();

    /// <summary>Id shared by every event from this process run.</summary>
    public static string Session => SessionId;

    /// <summary>Starts a correlation scope for one user action.</summary>
    public static DiagnosticOperation BeginOperation(string op)
        => new(op, Guid.NewGuid().ToString("N"), CurrentOperation.Value);

    /// <summary>Emits one NDJSON event. Never throws: diagnostics must not break the app.</summary>
    public static void Event(
        string op,
        string phase,
        object? fields = null,
        string? opId = null,
        double? durationMs = null,
        string? outcome = null)
    {
        if (!IsEnabled) return;
        try
        {
            WriteTo(LogPath, op, phase, fields, opId, durationMs, outcome);
        }
        catch
        {
            // A full disk or a bad override path must never affect the operation.
        }
    }

    internal static void WriteTo(
        string path,
        string op,
        string phase,
        object? fields = null,
        string? opId = null,
        double? durationMs = null,
        string? outcome = null)
    {
        var payload = new
        {
            ts = DateTimeOffset.Now.ToString("o"),
            pid = Environment.ProcessId,
            sid = SessionId,
            oid = opId ?? CurrentOperation.Value,
            op,
            phase,
            dur = durationMs,
            outcome,
            fields
        };
        string line = JsonSerializer.Serialize(payload);

        lock (Gate)
        {
            // Never append or rotate through a planted junction/symlink component:
            // the elevated process would otherwise write (and move/delete) attacker-
            // chosen targets with its token.
            if (PathSecurity.HasReparsePointComponent(path)) return;

            RotateIfNeeded(path);
            EnsureWriter(path);
            _writer!.WriteLine(Redact(line));
            _writer.Flush();
        }
    }

    private static void RotateIfNeeded(string path)
    {
        if (!string.Equals(_writerPath, path, StringComparison.OrdinalIgnoreCase) || _writer is null)
        {
            return;
        }

        try
        {
            if (new FileInfo(path).Length < MaxBytes) return;

            // Close the handle before moving: Windows cannot rename an open file.
            _writer.Dispose();
            _writer = null;

            string oldest = ChangeExtension(path, MaxBackups);
            if (File.Exists(oldest)) File.Delete(oldest);
            for (int i = MaxBackups - 1; i >= 1; i--)
            {
                string source = ChangeExtension(path, i);
                if (File.Exists(source)) File.Move(source, ChangeExtension(path, i + 1));
            }
            if (File.Exists(path)) File.Move(path, ChangeExtension(path, 1));
        }
        catch
        {
            // Rotation is best effort; a failed roll must not lose the current event.
        }
    }

    private static string ChangeExtension(string path, int index)
        => Path.ChangeExtension(path, $".{index}.ndjson");

    private static void EnsureWriter(string path)
    {
        if (_writer != null && string.Equals(_writerPath, path, StringComparison.OrdinalIgnoreCase)) return;

        _writer?.Dispose();
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        _writer = new StreamWriter(
            new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true
        };
        _writerPath = path;
    }

    internal static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        string result = SecretAssignment.Replace(text, "$1=<REDACTED>");
        result = BearerToken.Replace(result, "Bearer <REDACTED>");
        result = ApiToken.Replace(result, "<REDACTED>");
        result = QueryKeyToken.Replace(result, "$1<REDACTED>");
        result = GoogleApiKey.Replace(result, "<REDACTED>");
        result = BareProviderToken.Replace(result, "<REDACTED>");

        // JSON escapes backslashes, so mask both the raw and the escaped home path.
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
        {
            result = result.Replace(home.Replace("\\", "\\\\"), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
            result = result.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        // Any remaining C:\Users\<name> segment belongs to another profile (or a
        // relocated home): a username is identifying even when it is not ours.
        result = OtherUserProfile.Replace(result, "${1}[USER]");
        result = OtherUserProfileEscaped.Replace(result, "${1}[USER]");
        result = OtherUserProfileUnc.Replace(result, "${1}[USER]");

        return result;
    }

    /// <summary>
    /// One correlated operation. Disposing it closes the scope and records duration/outcome.
    /// </summary>
    public sealed class DiagnosticOperation : IDisposable
    {
        private readonly string _op;
        private readonly string _opId;
        private readonly string? _previous;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private string _outcome = "completed";

        internal DiagnosticOperation(string op, string opId, string? previous)
        {
            _op = op;
            _opId = opId;
            _previous = previous;
            CurrentOperation.Value = opId;
            Event(op, "start", opId: opId);
        }

        /// <summary>Marks how the operation ended before the scope is disposed.</summary>
        public void SetOutcome(string outcome) => _outcome = outcome;

        public void Dispose()
        {
            CurrentOperation.Value = _previous;
            _clock.Stop();
            Event(_op, "end", opId: _opId, durationMs: _clock.Elapsed.TotalMilliseconds, outcome: _outcome);
        }
    }
}
