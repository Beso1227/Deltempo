using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using WinTempCleaner.Core.Safety;

namespace WinTempCleaner.Core.Diagnostics;

/// <summary>How badly an incident affects the running app.</summary>
public enum DiagnosticSeverity
{
    Background,
    Recoverable,
    Fatal,
}

/// <summary>
/// One captured failure. Everything here is evidence for a human or
/// an agent fixing the bug — exception chain, sanitized stack,
/// measured system state, recent log tail — with private material
/// (secrets, usernames, home prefixes, file contents) removed by
/// <see cref="DiagnosticRedactor"/> before anything is written.
/// </summary>
public sealed class DiagnosticIncident
{
    public string IncidentId { get; set; } = string.Empty;
    public DateTimeOffset TimestampUtc { get; set; }
    public DiagnosticSeverity Severity { get; set; }
    public string Source { get; set; } = string.Empty;
    public string ErrorCode { get; set; } = string.Empty;
    public string ExceptionType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;

    /// <summary>Inner-exception chain, outermost first, already redacted.</summary>
    public List<string> ExceptionChain { get; set; } = new();

    public string StackTrace { get; set; } = string.Empty;
    public string AppVersion { get; set; } = string.Empty;
    public string OperatingSystem { get; set; } = string.Empty;
    public string Runtime { get; set; } = string.Empty;
    public string Architecture { get; set; } = string.Empty;
    public bool IsElevated { get; set; }

    /// <summary>Measured drive state at failure time (never invented).</summary>
    public long? SystemDriveFreeBytes { get; set; }
    public long? SystemDriveTotalBytes { get; set; }

    /// <summary>Redacted tail of the rolling trace log at capture time.</summary>
    public List<string> RecentLogTail { get; set; } = new();

    public string? BundleDirectory { get; set; }
    public string? BundleZipPath { get; set; }
}

/// <summary>
/// Local-only incident capture. Writes a small bounded bundle per
/// incident under %LOCALAPPDATA%\Deltempo\diagnostics\incidents\.
/// Nothing is uploaded; the bundle exists so the crash dialog, the
/// CLI, and agents can show/copy/report it on the user's say-so.
/// Reuses <see cref="LiveDiagnostics"/> for the log tail and the
/// central redactor instead of running a parallel logging stack.
/// </summary>
public static class DiagnosticIncidentService
{
    private const int MaxRecentLogLines = 60;
    private const int MaxBundlesKept = 20;
    private const long MaxBundleBytes = 512 * 1024;

    public static string GetDefaultIncidentsDirectory()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo", "diagnostics", "incidents");
    }

    public static string CreateIncidentId(DateTimeOffset utc)
    {
        string stamp = utc.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        return $"INC-{stamp}-{suffix}";
    }

    /// <summary>
    /// Captures an exception into a redacted incident and writes its
    /// bundle. Never throws: diagnostics must not become the crash.
    /// </summary>
    public static DiagnosticIncident Capture(
        Exception exception,
        string source,
        DiagnosticSeverity severity,
        string? appVersion = null,
        string? incidentsDirectory = null,
        IEnumerable<string>? recentLogLines = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var now = DateTimeOffset.UtcNow;
        var incident = new DiagnosticIncident
        {
            IncidentId = CreateIncidentId(now),
            TimestampUtc = now,
            Severity = severity,
            Source = string.IsNullOrWhiteSpace(source) ? "unknown" : DiagnosticRedactor.Redact(source),
            ErrorCode = ErrorCodeFor(exception),
            ExceptionType = exception.GetType().FullName ?? exception.GetType().Name,
            Message = DiagnosticRedactor.Redact(exception.Message),
            AppVersion = string.IsNullOrWhiteSpace(appVersion) ? ResolveAppVersion() : appVersion,
            OperatingSystem = RuntimeInformation.OSDescription,
            Runtime = RuntimeInformation.FrameworkDescription,
            Architecture = RuntimeInformation.OSArchitecture.ToString(),
            IsElevated = IsElevated(),
        };

        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            incident.ExceptionChain.Add(
                $"{current.GetType().Name}: {DiagnosticRedactor.Redact(current.Message)}");
        }

        incident.StackTrace = DiagnosticRedactor.Redact(exception.StackTrace);
        (incident.SystemDriveFreeBytes, incident.SystemDriveTotalBytes) = ProbeSystemDrive();

        bool includeTail = recentLogLines != null || IncludeLogTailFromSettings();
        incident.RecentLogTail = includeTail
            ? DiagnosticRedactor.RedactLines((recentLogLines ?? ReadRecentLogTail()).TakeLast(MaxRecentLogLines))
            : new List<string>();

        ApplySizeCaps(incident);

        try
        {
            WriteBundle(incident, incidentsDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Bundle is best-effort; the in-memory incident still lets
            // the caller show ID + details.
        }

        return incident;
    }

    public static string ErrorCodeFor(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception switch
        {
            IOException => "IO-ERROR",
            UnauthorizedAccessException => "ACCESS-DENIED",
            OutOfMemoryException => "OUT-OF-MEMORY",
            OperationCanceledException => "CANCELLED",
            InvalidOperationException => "INVALID-STATE",
            ArgumentException => "BAD-ARGUMENT",
            _ => "UNEXPECTED",
        };
    }

    public static string GetDefaultTraceLogPath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo", "logs", "deltempo.log");
    }

    /// <summary>Reads the last lines of the rolling trace log (best effort).</summary>
    public static List<string> ReadRecentLogTail(string? logPath = null, int maxLines = MaxRecentLogLines)
    {
        string path = logPath ?? GetDefaultTraceLogPath();
        var lines = new List<string>();
        try
        {
            if (!File.Exists(path) || PathSecurity.HasReparsePointComponent(path))
            {
                return lines;
            }

            // Read only the tail region: a multi-GB log (or one enormous line) must not
            // be slurped whole on every crash capture. Seek to the last 4 MiB and drop
            // the partial first line.
            long length = new FileInfo(path).Length;
            const long tailWindowBytes = 4 * 1024 * 1024;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (length > tailWindowBytes)
            {
                stream.Seek(length - tailWindowBytes, SeekOrigin.Begin);
            }

            using var reader = new StreamReader(stream);
            if (length > tailWindowBytes)
            {
                _ = reader.ReadLine(); // discard partial first line
            }

            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length > 8192)
                {
                    line = line[..8192];
                }

                lines.Add(line);
                if (lines.Count > maxLines * 2)
                {
                    lines.RemoveRange(0, lines.Count - maxLines);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Missing/unreadable log: empty tail, never a crash.
        }

        return lines.Skip(Math.Max(0, lines.Count - maxLines)).ToList();
    }

    /// <summary>
    /// Enforces <see cref="MaxBundleBytes"/> per field. The cap previously existed as an
    /// unused constant: exception messages, chains, stack traces and log lines were
    /// length-unbounded (only the log line COUNT was capped), so one pathological
    /// exception could write a bundle of any size. Budgets: message 8K chars, chain
    /// entries 4K each (max 8 kept + elision note), stack 32K, log tail 256K total.
    /// </summary>
    private static void ApplySizeCaps(DiagnosticIncident incident)
    {
        incident.Message = Truncate(incident.Message, 8192);
        incident.StackTrace = Truncate(incident.StackTrace, 32768);

        if (incident.ExceptionChain.Count > 8)
        {
            var kept = incident.ExceptionChain.Take(8).Select(s => Truncate(s, 4096)).ToList();
            kept.Add($"... ({incident.ExceptionChain.Count - 8} more exception(s) elided)");
            incident.ExceptionChain = kept;
        }
        else
        {
            for (int i = 0; i < incident.ExceptionChain.Count; i++)
            {
                incident.ExceptionChain[i] = Truncate(incident.ExceptionChain[i], 4096);
            }
        }

        const int tailBudgetChars = 256 * 1024;
        int used = 0;
        var tail = new List<string>();
        for (int i = incident.RecentLogTail.Count - 1; i >= 0; i--)
        {
            string line = Truncate(incident.RecentLogTail[i], 4096);
            used += line.Length + 1;
            if (used > tailBudgetChars && tail.Count > 0)
            {
                break;
            }

            tail.Add(line);
        }

        tail.Reverse();
        incident.RecentLogTail = tail;
    }

    private static string Truncate(string? value, int maxChars)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxChars)
        {
            return value ?? string.Empty;
        }

        return value[..maxChars] + "\n... (truncated)";
    }

    public static void WriteBundle(DiagnosticIncident incident, string? incidentsDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(incident);
        ApplySizeCaps(incident);
        string root = incidentsDirectory ?? GetDefaultIncidentsDirectory();
        if (PathSecurity.HasReparsePointComponent(root))
        {
            throw new IOException("Diagnostics directory contains a reparse point; refusing to write.");
        }

        string dir = Path.Combine(root, incident.IncidentId);
        Directory.CreateDirectory(dir);
        incident.BundleDirectory = dir;

        var manifest = new Dictionary<string, object?>
        {
            ["incidentId"] = incident.IncidentId,
            ["timestampUtc"] = incident.TimestampUtc.ToString("o"),
            ["severity"] = incident.Severity.ToString(),
            ["source"] = incident.Source,
            ["errorCode"] = incident.ErrorCode,
            ["exceptionType"] = incident.ExceptionType,
            ["appVersion"] = incident.AppVersion,
            ["operatingSystem"] = incident.OperatingSystem,
            ["runtime"] = incident.Runtime,
            ["architecture"] = incident.Architecture,
            ["isElevated"] = incident.IsElevated,
            ["systemDriveFreeBytes"] = incident.SystemDriveFreeBytes,
            ["systemDriveTotalBytes"] = incident.SystemDriveTotalBytes,
        };
        File.WriteAllText(Path.Combine(dir, "manifest.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));

        var summary = new StringBuilder();
        summary.AppendLine($"Incident: {incident.IncidentId}");
        summary.AppendLine($"When:     {incident.TimestampUtc:o}");
        summary.AppendLine($"Severity: {incident.Severity}");
        summary.AppendLine($"Source:   {incident.Source}");
        summary.AppendLine($"Error:    {incident.ErrorCode} — {incident.ExceptionType}");
        summary.AppendLine($"Message:  {incident.Message}");
        summary.AppendLine($"Version:  Deltempo {incident.AppVersion} on {incident.OperatingSystem} ({incident.Architecture}, elevated={incident.IsElevated})");
        if (incident.SystemDriveFreeBytes.HasValue && incident.SystemDriveTotalBytes.HasValue)
        {
            summary.AppendLine($"Drive:    {incident.SystemDriveFreeBytes.Value} free of {incident.SystemDriveTotalBytes.Value} bytes");
        }
        summary.AppendLine();
        summary.AppendLine("What happened:");
        foreach (string step in incident.ExceptionChain)
        {
            summary.AppendLine($"  {step}");
        }
        File.WriteAllText(Path.Combine(dir, "summary.txt"), summary.ToString());

        var error = new StringBuilder();
        error.AppendLine(incident.ExceptionChain.Count > 0 ? incident.ExceptionChain[0] : incident.Message);
        foreach (string step in incident.ExceptionChain.Skip(1))
        {
            error.AppendLine($"---> {step}");
        }
        if (!string.IsNullOrWhiteSpace(incident.StackTrace))
        {
            error.AppendLine();
            error.AppendLine(incident.StackTrace);
        }
        File.WriteAllText(Path.Combine(dir, "error.txt"), error.ToString());

        File.WriteAllText(
            Path.Combine(dir, "app.log"),
            string.Join(Environment.NewLine, incident.RecentLogTail) + Environment.NewLine);

        PruneOldBundles(root, MaxKeptFromSettings());
    }

    private static bool IncludeLogTailFromSettings()
    {
        try { return WinTempCleaner.Services.SettingsService.Current.DiagnosticIncludeLogTail; }
        catch { return true; }
    }

    private static int MaxKeptFromSettings()
    {
        try { return Math.Clamp(WinTempCleaner.Services.SettingsService.Current.DiagnosticMaxBundlesKept, 1, 100); }
        catch { return MaxBundlesKept; }
    }

    /// <summary>Deletes oldest incident folders beyond the retention count.</summary>
    public static int PruneOldBundles(string? incidentsDirectory = null, int maxKept = MaxBundlesKept)
    {
        string root = incidentsDirectory ?? GetDefaultIncidentsDirectory();
        if (!Directory.Exists(root))
        {
            return 0;
        }

        var dirs = new DirectoryInfo(root).EnumerateDirectories()
            .OrderByDescending(d => d.LastWriteTimeUtc)
            .ToList();
        int deleted = 0;
        foreach (var dir in dirs.Skip(Math.Max(0, maxKept)))
        {
            try
            {
                Directory.Delete(dir.FullName, recursive: true);
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort pruning.
            }
        }

        return deleted;
    }

    /// <summary>Lists incident ids newest-first (folder names).</summary>
    public static List<string> ListIncidentIds(string? incidentsDirectory = null)
    {
        string root = incidentsDirectory ?? GetDefaultIncidentsDirectory();
        if (!Directory.Exists(root))
        {
            return new List<string>();
        }

        return new DirectoryInfo(root).EnumerateDirectories()
            .OrderByDescending(d => d.LastWriteTimeUtc)
            .Select(d => d.Name)
            .ToList();
    }

    private static string ResolveAppVersion()
    {
        try
        {
            var asm = typeof(DiagnosticIncidentService).Assembly.GetName().Version;
            return asm != null ? asm.ToString(3) : "unknown";
        }
        catch
        {
            return "unknown";
        }
    }

    private static bool IsElevated()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private static (long? Free, long? Total) ProbeSystemDrive()
    {
        try
        {
            string root = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            var drive = new DriveInfo(root);
            if (!drive.IsReady)
            {
                return (null, null);
            }

            return (drive.AvailableFreeSpace, drive.TotalSize);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (null, null);
        }
    }
}
