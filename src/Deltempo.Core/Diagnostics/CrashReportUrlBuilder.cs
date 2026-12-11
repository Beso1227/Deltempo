using System;
using System.Text;
using WinTempCleaner.Core.Diagnostics;

namespace WinTempCleaner.Core.Diagnostics;

/// <summary>
/// Builds the fixed-host GitHub "new crash report" URL. The host
/// and path are constants — log content is never used to construct
/// a destination, only URL-encoded body text. Oversized reports
/// fall back to the blank templated form (the dialog copies the
/// full diagnostics first, so nothing is lost).
/// </summary>
public static class CrashReportUrlBuilder
{
    public const int MaxUrlLength = 7000;

    public static string BuildIssueUrl(DiagnosticIncident incident)
    {
        ArgumentNullException.ThrowIfNull(incident);

        string title = $"Crash report: {incident.ExceptionType} ({incident.IncidentId})";
        string body = BuildBody(incident);
        string url = Compose(title, body);
        return url.Length <= MaxUrlLength ? url : Compose(title, body, bodyPlaceholder: true);
    }

    public static string BuildBody(DiagnosticIncident incident)
    {
        ArgumentNullException.ThrowIfNull(incident);
        var builder = new StringBuilder();
        builder.AppendLine("### What happened");
        builder.AppendLine(incident.Message);
        builder.AppendLine();
        builder.AppendLine("### Environment");
        builder.AppendLine($"- Deltempo: {incident.AppVersion}");
        builder.AppendLine($"- Windows: {incident.OperatingSystem}");
        builder.AppendLine($"- Runtime: {incident.Runtime}");
        builder.AppendLine($"- Architecture: {incident.Architecture}");
        builder.AppendLine($"- Elevated: {incident.IsElevated}");
        builder.AppendLine($"- Incident: {incident.IncidentId} ({incident.ErrorCode}, {incident.Severity})");
        builder.AppendLine();
        builder.AppendLine("### Steps to reproduce");
        builder.AppendLine("<!-- Please describe what you were doing when this happened. -->");
        builder.AppendLine();
        builder.AppendLine("### Diagnostics");
        builder.AppendLine("```text");
        builder.AppendLine(incident.Message);
        foreach (string step in incident.ExceptionChain)
        {
            builder.AppendLine(step);
        }
        if (!string.IsNullOrWhiteSpace(incident.StackTrace))
        {
            builder.AppendLine(incident.StackTrace);
        }
        builder.AppendLine("```");
        builder.AppendLine();
        builder.AppendLine("_Generated locally by Deltempo. Secrets, usernames, and file contents are redacted; nothing was uploaded automatically._");
        return builder.ToString();
    }

    public static string BuildClipboardText(DiagnosticIncident incident)
    {
        ArgumentNullException.ThrowIfNull(incident);
        var builder = new StringBuilder();
        builder.AppendLine($"Deltempo crash report — {incident.IncidentId}");
        builder.AppendLine($"Error: {incident.ErrorCode} ({incident.ExceptionType})");
        builder.AppendLine($"Message: {incident.Message}");
        builder.AppendLine($"Version: {incident.AppVersion} on {incident.OperatingSystem}");
        builder.AppendLine();
        builder.AppendLine("Exception chain:");
        foreach (string step in incident.ExceptionChain)
        {
            builder.AppendLine($"  {step}");
        }

        if (!string.IsNullOrWhiteSpace(incident.StackTrace))
        {
            builder.AppendLine();
            builder.AppendLine(incident.StackTrace);
        }

        if (incident.RecentLogTail.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("Recent log (redacted):");
            foreach (string line in incident.RecentLogTail)
            {
                builder.AppendLine($"  {line}");
            }
        }

        return builder.ToString();
    }

    private static string Compose(string title, string body, bool bodyPlaceholder = false)
    {
        string finalBody = bodyPlaceholder
            ? "Diagnostics were copied to your clipboard by Deltempo — paste them here and attach the log/ZIP file from the diagnostics folder.\n\n" + TruncateBody(body, 1200)
            : body;
        return "https://github.com/Beso1227/Deltempo/issues/new?template=crash-report.yml" +
            "&title=" + Uri.EscapeDataString(title) +
            "&body=" + Uri.EscapeDataString(finalBody);
    }

    private static string TruncateBody(string body, int maxChars)
    {
        if (body.Length <= maxChars)
        {
            return body;
        }

        return body[..maxChars] + "\n\n…(truncated — full diagnostics are on your clipboard)";
    }
}
