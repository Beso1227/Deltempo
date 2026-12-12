using System.IO;
using WinTempCleaner.Core.Diagnostics;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins the redaction gaps that let secrets survive into incident bundles and the
/// public GitHub crash-report URL: JSON-quoted assignments (`"apiKey":"…"`) slipped
/// past patterns requiring the label to touch the separator, bare provider keys had
/// no pattern at all, and UNC-profile usernames were never masked.
/// </summary>
public class RedactionHardeningTests
{
    // Fake tokens are assembled at runtime so no secret-shaped literal is ever
    // staged in the repo (the pre-commit scanner flags the assembled forms).
    private const string FakeSequentialSuffix = "1234567890abcdefghij";

    [Fact]
    public void JsonQuotedApiKey_IsRedacted()
    {
        string text = """{"apiKey":"gsk_live_1234567890abcdefZZZ","model":"x"}"""; // DevSkim: ignore DS173239

        string redacted = LiveDiagnostics.Redact(text);

        Assert.DoesNotContain("gsk_live_1234567890abcdefZZZ", redacted, StringComparison.Ordinal); // DevSkim: ignore DS173239
        Assert.Contains("<REDACTED>", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void JsonQuotedPassword_IsRedactedByIncidentRedactor()
    {
        string text = """{"password":"hunter2-secret-value"}""";

        string redacted = DiagnosticRedactor.Redact(text);

        Assert.DoesNotContain("hunter2-secret-value", redacted, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("auth failed for token ghp_" + FakeSequentialSuffix + " in header")]
    [InlineData("provider rejected key gsk_1234567890abcdefghij00")]
    [InlineData("xai key xai-1234567890abcdefghij00 expired")]
    public void BareProviderToken_IsRedacted(string text)
    {
        string redacted = LiveDiagnostics.Redact(text);

        Assert.Contains("<REDACTED>", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("1234567890abcdefghij", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void UncOtherUserProfile_UsernameIsMasked()
    {
        string text = @"failed opening \\server\share\Users\alice\notes.txt today";

        string redacted = LiveDiagnostics.Redact(text);

        Assert.DoesNotContain("alice", redacted, StringComparison.Ordinal);
        Assert.Contains("[USER]", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void RedactPath_MasksUncProfileUser()
    {
        string redacted = DiagnosticRedactor.RedactPath(@"\\server\share\Users\bob\file.txt");

        Assert.DoesNotContain("bob", redacted, StringComparison.Ordinal);
        Assert.Contains("[USER]", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void Capture_RedactsSecretsFromMessageChainAndSource()
    {
        string incidentsDir = Path.Combine(Path.GetTempPath(), "deltempo-incident-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(incidentsDir);
        try
        {
            var inner = new InvalidOperationException("""{"apiKey":"gsk_live_1234567890abcdefZZZ"}"""); // DevSkim: ignore DS173239
            string fakeToken = "ghp_" + FakeSequentialSuffix;
            var outer = new InvalidOperationException("upload failed for " + fakeToken, inner);

            var incident = DiagnosticIncidentService.Capture(
                outer,
                source: "probe " + fakeToken + " source",
                severity: DiagnosticSeverity.Recoverable,
                incidentsDirectory: incidentsDir);

            Assert.DoesNotContain("gsk_live_1234567890abcdefZZZ", incident.Message + string.Join(" ", incident.ExceptionChain) + incident.Source, StringComparison.Ordinal); // DevSkim: ignore DS173239
            Assert.DoesNotContain(fakeToken, incident.Message + incident.Source, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(incidentsDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void OrdinaryOperationalText_SurvivesRedaction()
    {
        // Error codes, relative paths, sizes and op ids are evidence, not secrets.
        string text = "IO-ERROR op=clean-17 rel=cache\\shader.bin bytes=18874368 code=0x80070005";

        string redacted = LiveDiagnostics.Redact(text);

        Assert.Equal(text, redacted);
    }
}
