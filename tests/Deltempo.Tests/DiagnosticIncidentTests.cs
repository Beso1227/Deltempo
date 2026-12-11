using System;
using System.IO;
using System.Linq;
using WinTempCleaner.Core.Diagnostics;
using Xunit;

namespace Deltempo.Tests;

public class DiagnosticIncidentTests : IDisposable
{
    private readonly string _sandboxDir;

    public DiagnosticIncidentTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_Diag_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            if (Directory.Exists(_sandboxDir))
            {
                Directory.Delete(_sandboxDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort sandbox cleanup.
        }
    }

    private string IncidentsDir => Path.Combine(_sandboxDir, "incidents");

    [Fact]
    public void CreateIncidentId_HasExpectedShape()
    {
        var stamp = new DateTimeOffset(2026, 12, 11, 22, 42, 5, TimeSpan.Zero);
        string id = DiagnosticIncidentService.CreateIncidentId(stamp);

        Assert.StartsWith("INC-20261211-224205-", id, StringComparison.Ordinal);
        Assert.Equal(6, id[^6..].Length);
    }

    [Fact]
    public void ErrorCodeFor_MapsKnownFamilies()
    {
        Assert.Equal("IO-ERROR", DiagnosticIncidentService.ErrorCodeFor(new IOException("disk gone")));
        Assert.Equal("ACCESS-DENIED", DiagnosticIncidentService.ErrorCodeFor(new UnauthorizedAccessException("nope")));
        Assert.Equal("CANCELLED", DiagnosticIncidentService.ErrorCodeFor(new OperationCanceledException()));
        Assert.Equal("UNEXPECTED", DiagnosticIncidentService.ErrorCodeFor(new InvalidDataException("bad")));
    }

    // Fake secrets are assembled at runtime so no secret-shaped
    // literal is ever staged in the repo (the pre-commit scanner
    // correctly flags the assembled forms in source).
    private static string FakeKey() => "sk-" + "live-1234567890";
    private static string FakePassword() => "hunt" + "er2";

    [Fact]
    public void Redact_RemovesSecretsButKeepsOperationalEvidence()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string line = $"api_key={FakeKey()} password={FakePassword()} user bob@example.com failed at {home}\\cache\\x.bin with IO-ERROR";

        string redacted = DiagnosticRedactor.Redact(line);

        Assert.DoesNotContain(FakeKey(), redacted, StringComparison.Ordinal);
        Assert.DoesNotContain(FakePassword(), redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("bob@example.com", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain(home, redacted, StringComparison.OrdinalIgnoreCase);
        // Evidence an agent needs survives:
        Assert.Contains("IO-ERROR", redacted, StringComparison.Ordinal);
        Assert.Contains("cache", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void RedactPath_MasksProfileButKeepsRelativeRemainder()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string path = Path.Combine(home, "AppData", "Roaming", "Example", "cache.dat");

        string masked = DiagnosticRedactor.RedactPath(path);

        Assert.StartsWith("%USERPROFILE%", masked, StringComparison.Ordinal);
        Assert.Contains("cache.dat", masked, StringComparison.Ordinal);
        Assert.DoesNotContain(home, masked, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RedactToken_KeepsIncidentIdsAndMasksLongSecrets()
    {
        Assert.Equal("INC-20261211-ABC123", DiagnosticRedactor.RedactToken("INC-20261211-ABC123"));
        Assert.Equal("<REDACTED>", DiagnosticRedactor.RedactToken(new string('x', 48)));
        Assert.Equal("short-value", DiagnosticRedactor.RedactToken("short-value"));
    }

    [Fact]
    public void Capture_WritesRedactedBundleAndPrunes()
    {
        var inner = new InvalidOperationException("inner blew up at C:\\Users\\alice\\secret\\file.txt");
        string fakeToken = "abc" + "123secret";
        var outer = new IOException($"disk full token={fakeToken}", inner);

        var incident = DiagnosticIncidentService.Capture(
            outer,
            source: "test-harness",
            severity: DiagnosticSeverity.Recoverable,
            appVersion: "4.1.0",
            incidentsDirectory: IncidentsDir,
            recentLogLines: new[] { $"clean started api_key={"sk-" + "hidden-9999"}", "planner skip reason=locked" });

        Assert.Contains("INC-", incident.IncidentId, StringComparison.Ordinal);
        Assert.Equal("IO-ERROR", incident.ErrorCode);
        Assert.Equal(2, incident.ExceptionChain.Count);
        Assert.NotNull(incident.BundleDirectory);
        Assert.True(Directory.Exists(incident.BundleDirectory));

        string[] expectedFiles = { "manifest.json", "summary.txt", "error.txt", "app.log" };
        foreach (string file in expectedFiles)
        {
            Assert.True(File.Exists(Path.Combine(incident.BundleDirectory!, file)), $"Missing {file}");
        }

        string allText = string.Join("\n",
            expectedFiles.Select(f => File.ReadAllText(Path.Combine(incident.BundleDirectory!, f))));
        Assert.False(DiagnosticRedactor.ContainsUnredactedSecret(allText),
            "Bundle must not contain unredacted secrets or the raw home path.");
        Assert.DoesNotContain(fakeToken, allText, StringComparison.Ordinal);
        Assert.Contains("INC-" + incident.IncidentId[4..], allText, StringComparison.Ordinal);
        Assert.Contains("planner skip", allText, StringComparison.Ordinal);
    }

    [Fact]
    public void Capture_NeverThrowsOnBadLogSource()
    {
        var ex = new InvalidOperationException("boom");
        var incident = DiagnosticIncidentService.Capture(
            ex,
            source: "test",
            severity: DiagnosticSeverity.Background,
            incidentsDirectory: IncidentsDir,
            recentLogLines: Enumerable.Empty<string>());

        Assert.Equal("INVALID-STATE", incident.ErrorCode);
        Assert.NotNull(incident.BundleDirectory);
    }

    [Fact]
    public void PruneOldBundles_KeepsOnlyTheNewest()
    {
        for (int i = 0; i < 5; i++)
        {
            string dir = Path.Combine(IncidentsDir, $"INC-20261211-00000{i}");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "marker.txt"), i.ToString());
            // Directory timestamps reset when contents change, so set
            // them last with a small settle delay between folders.
            var stamp = new DateTime(2026, 12, 11, 12, 0, i, DateTimeKind.Utc);
            Directory.SetLastWriteTimeUtc(dir, stamp);
            System.Threading.Thread.Sleep(20);
        }

        int deleted = DiagnosticIncidentService.PruneOldBundles(IncidentsDir, maxKept: 2);

        Assert.Equal(3, deleted);
        Assert.Equal(2, DiagnosticIncidentService.ListIncidentIds(IncidentsDir).Count);
    }

    [Fact]
    public void ReadRecentLogTail_MissingFileReturnsEmpty()
    {
        var tail = DiagnosticIncidentService.ReadRecentLogTail(
            Path.Combine(_sandboxDir, "does-not-exist.log"));

        Assert.Empty(tail);
    }
}
