using System;
using System.IO;
using WinTempCleaner.Core.Diagnostics;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// The dev bridge is opt-in and read-only, but its file must never become a place
/// where credentials leak, and its format must stay tail-friendly NDJSON.
/// </summary>
public class LiveDiagnosticsTests
{
    [Fact]
    public void Redact_RemovesCredentialsFromEventLines()
    {
        string line = "auth Bearer ABCdef123456789 api_key: sk-live-ABCDEFGH1234";
        string redacted = LiveDiagnostics.Redact(line);

        Assert.DoesNotContain("ABCdef123456789", redacted);
        Assert.DoesNotContain("sk-live", redacted);
        Assert.Contains("<REDACTED>", redacted);

        // Home paths identify the user and must never reach a log that can be shared.
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string withHome = "location=" + Path.Combine(home, "Documents", "notes.txt");
        Assert.DoesNotContain(home, LiveDiagnostics.Redact(withHome), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("%USERPROFILE%", LiveDiagnostics.Redact(withHome));
    }

    [Fact]
    public void WriteTo_AppendsTailFriendlyNdjson()
    {
        string path = Path.Combine(Path.GetTempPath(),
            "deltempo_devlog_test_" + Guid.NewGuid().ToString("N") + ".ndjson");
        try
        {
            LiveDiagnostics.WriteTo(path, "clean", "progress", new { pct = 42, target = "Recycle Bin" });

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            string json = reader.ReadToEnd();
            Assert.Contains("\"op\":\"clean\"", json);
            Assert.Contains("\"phase\":\"progress\"", json);
            Assert.Contains("\"pct\":42", json);
            // Correlation: every event carries the process-wide session id.
            Assert.Contains("\"sid\":", json);
            Assert.EndsWith(Environment.NewLine, json);
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }
}
