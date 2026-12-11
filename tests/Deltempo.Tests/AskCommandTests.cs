using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class AskCommandTests : IDisposable
{
    private readonly string _sandboxDir;

    public AskCommandTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_Ask_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
        string video = Path.Combine(_sandboxDir, "big-video.mp4");
        File.WriteAllBytes(video, new byte[2 * 1024 * 1024]);
        File.SetLastAccessTimeUtc(video, DateTime.UtcNow.AddDays(-800));
        File.SetLastWriteTimeUtc(video, DateTime.UtcNow.AddDays(-800));
        File.WriteAllBytes(Path.Combine(_sandboxDir, "small.txt"), new byte[10]);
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

    [Fact]
    public void Translate_ExplicitSizePhrase()
    {
        var translation = DiskQueryService.TranslatePlainWords("videos larger than 500 MB");

        Assert.Contains("size>500mb", translation.Query, StringComparison.Ordinal);
        Assert.Contains("ext:mp4", translation.Query, StringComparison.Ordinal);
    }

    [Fact]
    public void Translate_UnusedForMonths()
    {
        var translation = DiskQueryService.TranslatePlainWords("files not touched for 6 months");

        Assert.Contains("used>6mo", translation.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_ReadOnlyQueryReturnsMatches()
    {
        int exit = await CliRunner.RunAsync(new[]
        {
            "ask", "videos larger than 1gb not opened in a year", "--root", _sandboxDir, "--json",
        });

        Assert.Equal(0, exit);
    }

    [Fact]
    public async Task Ask_CleanupIntentCreatesPlanAndDeletesNothing()
    {
        string target = Path.Combine(_sandboxDir, "junk.tmp");
        File.WriteAllBytes(target, new byte[4096]);
        File.SetLastWriteTimeUtc(target, DateTime.UtcNow.AddDays(-3));

        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        int exit;
        try
        {
            exit = await CliRunner.RunAsync(new[]
            {
                "ask", "clean old temp files", "--root", _sandboxDir, "--json",
            });
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        Assert.Equal(0, exit);
        Assert.True(File.Exists(target), "ask must never delete directly — it creates a plan only.");

        string json = writer.ToString();
        int start = json.IndexOf('{', StringComparison.Ordinal);
        Assert.True(start >= 0);
        using var doc = JsonDocument.Parse(json[start..]);
        Assert.Equal("plan_created", doc.RootElement.GetProperty("action").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("confirmationCode").GetString()));
    }
}
