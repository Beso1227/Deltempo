using System;
using System.Collections.Generic;
using WinTempCleaner.Core.Diagnostics;
using Xunit;

namespace Deltempo.Tests;

public class CrashReportTests
{
    private static DiagnosticIncident SampleIncident()
    {
        return new DiagnosticIncident
        {
            IncidentId = "INC-20261211-ABC123",
            TimestampUtc = new DateTimeOffset(2026, 12, 11, 22, 42, 0, TimeSpan.Zero),
            Severity = DiagnosticSeverity.Fatal,
            Source = "gui-dispatcher",
            ErrorCode = "IO-ERROR",
            ExceptionType = "System.IO.IOException",
            Message = "The process cannot access the file because it is being used by another process.",
            ExceptionChain = new List<string>
            {
                "IOException: The process cannot access the file because it is being used by another process.",
                "InvalidOperationException: cleanup tree is busy",
            },
            StackTrace = "   at WinTempCleaner.Core.Cleaning.CleanupExecutor.Execute()",
            AppVersion = "4.1.0",
            OperatingSystem = "Microsoft Windows 11",
            Runtime = ".NET 10.0",
            Architecture = "X64",
            IsElevated = true,
        };
    }

    [Fact]
    public void BuildIssueUrl_UsesFixedGitHubHostAndTemplate()
    {
        string url = CrashReportUrlBuilder.BuildIssueUrl(SampleIncident());

        Assert.StartsWith("https://github.com/Beso1227/Deltempo/issues/new?template=crash-report.yml", url, StringComparison.Ordinal);
        Assert.True(url.Length <= CrashReportUrlBuilder.MaxUrlLength, $"URL too long: {url.Length}");
        Assert.Contains("INC-20261211-ABC123", Uri.UnescapeDataString(url), StringComparison.Ordinal);
    }

    [Fact]
    public void BuildIssueUrl_EscapesSpecialCharsInTitleAndBody()
    {
        var incident = SampleIncident();
        incident.Message = "failed with \"quotes\" & <tags> and 100% symbols";
        incident.ExceptionChain = new List<string> { "IOException: " + incident.Message };

        string url = CrashReportUrlBuilder.BuildIssueUrl(incident);
        string decoded = Uri.UnescapeDataString(url);

        Assert.Contains("quotes", decoded, StringComparison.Ordinal);
        Assert.DoesNotContain("title=Crash report: System.IO.IOException (INC-20261211-ABC123)&body=failed with \"quotes\"", url, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildIssueUrl_OversizedReportFallsBackToPlaceholderBody()
    {
        var incident = SampleIncident();
        incident.Message = new string('x', 20000);
        incident.ExceptionChain = new List<string> { "IOException: " + incident.Message };
        incident.StackTrace = new string('y', 20000);

        string url = CrashReportUrlBuilder.BuildIssueUrl(incident);

        Assert.True(url.Length <= CrashReportUrlBuilder.MaxUrlLength, $"Fallback URL too long: {url.Length}");
        Assert.Contains(Uri.EscapeDataString("Diagnostics were copied"), url, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildClipboardText_ContainsChainAndLogTail()
    {
        var incident = SampleIncident();
        incident.RecentLogTail = new List<string> { "clean started", "planner skip reason=locked" };

        string text = CrashReportUrlBuilder.BuildClipboardText(incident);

        Assert.Contains("INC-20261211-ABC123", text, StringComparison.Ordinal);
        Assert.Contains("IOException:", text, StringComparison.Ordinal);
        Assert.Contains("planner skip reason=locked", text, StringComparison.Ordinal);
    }
}
