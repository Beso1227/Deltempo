using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

// Same collection as CliRunnerTests — see AskCommandTests: Console.Out is
// process-global and these suites redirect it across awaits.
[Collection("SettingsService")]
public class HealthReportTests : IDisposable
{
    private readonly string _sandboxDir;

    public HealthReportTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_Health_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
        File.WriteAllBytes(Path.Combine(_sandboxDir, "sample.bin"), new byte[2048]);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        CliRunner.TargetsResolver = null;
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

    [Fact]
    public async Task BuildAsync_QuickReportHasSchemaAndMeasuredSections()
    {
        var report = await HealthReportService.BuildAsync(new HealthReportService.Options { RootPath = _sandboxDir }, cancellationToken: TestContext.Current.CancellationToken);
        string json = JsonSerializer.Serialize(report);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("pc-health-report/v1", root.GetProperty("schema").GetString());
        Assert.False(root.GetProperty("deep").GetBoolean());
        Assert.True(root.TryGetProperty("drive", out _));
        Assert.True(root.TryGetProperty("memory", out _));
        Assert.True(root.TryGetProperty("volume", out _));
        Assert.True(root.TryGetProperty("history", out _));

        // Quick mode must not pay for duplicate/Steam scans.
        Assert.Equal(JsonValueKind.Null, root.GetProperty("duplicates").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("steam").ValueKind);
    }

    [Fact]
    public async Task CliRunner_ReportJson_ReturnsZeroAndPureJson()
    {
        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        int exitCode;
        try
        {
            exitCode = await CliRunner.RunAsync(new[] { "report", "--json", "--root", _sandboxDir });
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        Assert.Equal(0, exitCode);
        string output = writer.ToString();
        int jsonStart = output.IndexOf('{', StringComparison.Ordinal);
        Assert.True(jsonStart >= 0, "JSON output must contain an object.");
        // Everything from the first brace to the end must be valid JSON:
        // banner/animation/extra lines on stdout would break this.
        using var doc = JsonDocument.Parse(output[jsonStart..]);
        Assert.Equal("pc-health-report/v1", doc.RootElement.GetProperty("schema").GetString());
    }

    [Fact]
    public async Task CliRunner_ReportText_ReturnsZero()
    {
        int exitCode = await CliRunner.RunAsync(new[] { "report", "--root", _sandboxDir });
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public async Task BuildAsync_RootPathIsRedactedInReport()
    {
        var report = await HealthReportService.BuildAsync(new HealthReportService.Options { RootPath = _sandboxDir }, cancellationToken: TestContext.Current.CancellationToken);
        string json = JsonSerializer.Serialize(report);

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.DoesNotContain(home, json, StringComparison.OrdinalIgnoreCase);
    }
}
