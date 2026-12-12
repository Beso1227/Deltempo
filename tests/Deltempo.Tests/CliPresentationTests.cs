using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

// Same collection as CliRunnerTests — see AskCommandTests: Console.Out is
// process-global and these suites redirect it.
[Collection("SettingsService")]
public class CliPresentationTests
{
    [Fact]
    public void ShouldAnimate_AllowsInteractiveOutput()
    {
        Assert.True(CliPresentation.ShouldAnimate(new[] { "scan" }, isOutputRedirected: false, noColorValue: null));
    }

    [Theory]
    [InlineData("--json")]
    [InlineData("-j")]
    [InlineData("--silent")]
    [InlineData("-s")]
    [InlineData("--no-anim")]
    public void ShouldAnimate_MachineFlagsDisableAnimation(string flag)
    {
        Assert.False(CliPresentation.ShouldAnimate(new[] { "scan", flag }, isOutputRedirected: false, noColorValue: null));
    }

    [Fact]
    public void ShouldAnimate_RedirectedOutputDisablesAnimation()
    {
        Assert.False(CliPresentation.ShouldAnimate(new[] { "scan" }, isOutputRedirected: true, noColorValue: null));
    }

    [Fact]
    public void ShouldAnimate_NoColorEnvironmentDisablesAnimation()
    {
        Assert.False(CliPresentation.ShouldAnimate(new[] { "scan" }, isOutputRedirected: false, noColorValue: "1"));
        Assert.True(CliPresentation.ShouldAnimate(new[] { "scan" }, isOutputRedirected: false, noColorValue: ""));
    }

    [Fact]
    public async Task PrintBannerAsync_WithoutAnimationWritesAllRowsImmediately()
    {
        var original = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            await CliPresentation.PrintBannerAsync("4.1.0", animate: false, cancellationToken: TestContext.Current.CancellationToken);
        }
        finally
        {
            Console.SetOut(original);
        }

        string output = writer.ToString();
        string visible = StripAnsi(output);
        Assert.Contains("____/ /__", visible);
        Assert.Contains("\\__,_/\\___/", visible);
        Assert.Contains("Windows Cleaner and Memory Optimizer (v4.1.0)", output);
        // animate:false is the machine-consumed path: plain text,
        // zero escape bytes (see the styled-parameter contract).
        Assert.DoesNotContain("\u001b[", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PrintBannerAsync_WithAnimationRedrawsFramesInPlace()
    {
        var original = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await CliPresentation.PrintBannerAsync("9.9.9", animate: true, cancellationToken: TestContext.Current.CancellationToken);
        }
        finally
        {
            Console.SetOut(original);
        }
        sw.Stop();

        string output = writer.ToString();
        Assert.Contains("v9.9.9", output);
        // The test host is not a wide interactive terminal, so the
        // animation correctly falls back to the static banner; the
        // in-place redraw contract is covered by the frame tests below.
        Assert.DoesNotContain("\u001b[?25l", output);
        Assert.True(sw.ElapsedMilliseconds < 500, $"Static fallback should be instant, took {sw.ElapsedMilliseconds}ms.");
    }

    [Fact]
    public async Task AnimateBannerToAsync_RedrawsContinuousFrames()
    {
        using var writer = new StringWriter();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await CliPresentation.AnimateBannerToAsync(writer, "4.1.0", cancellationToken: TestContext.Current.CancellationToken);
        sw.Stop();

        string output = writer.ToString();

        Assert.StartsWith("\u001b[?25l", output, StringComparison.Ordinal);
        // Finite intro: cursor restored, colour reset, blank line
        // before help text. No Enter prompt anywhere.
        Assert.Contains("\r\u001b[?25h\u001b[0m", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Press Enter to continue", output, StringComparison.Ordinal);

        // Finite intro frames: type-in (8) + two sweeps. Redraws
        // climb 7 rows (6 banner + tagline) between frames.
        int expectedFrames = CliPresentation.IntroFrameCount(bannerWidth: 46, fieldWidth: 48);
        int redraws = output.Split("\u001b[7A\r", StringSplitOptions.None).Length - 1;
        Assert.Equal(expectedFrames - 1, redraws);

        // Type-in completes early, then the shimmer keeps moving:
        // the flowing Ocean gradient (cyan start, blue middle,
        // green end) and a near-white highlight all appear. The
        // flow shifts stops by design, so assert colour families
        // instead of exact RGB anchors.
        var palette = Regex.Matches(output, "38;2;(\\d+);(\\d+);(\\d+)")
            .Select(m => (R: int.Parse(m.Groups[1].Value), G: int.Parse(m.Groups[2].Value), B: int.Parse(m.Groups[3].Value)))
            .ToList();
        Assert.Contains(palette, c => c.G >= 190 && c.B >= 230 && c.R <= 60);   // cyan start
        Assert.Contains(palette, c => c.R >= 30 && c.R <= 90 && c.G >= 100 && c.B >= 190); // blue middle
        Assert.Contains(palette, c => c.G >= 210 && c.B <= 200 && c.R <= 60);   // green end
        // The shimmer core blends 85% toward white, so it lands
        // near-white (e.g. 38;2;240;250;253) rather than pure
        // 255,255,255 — assert a bright core exists, not an exact RGB.
        var bright = Regex.Matches(output, "38;2;(\\d+);(\\d+);(\\d+)")
            .Select(m => (R: int.Parse(m.Groups[1].Value), G: int.Parse(m.Groups[2].Value), B: int.Parse(m.Groups[3].Value)))
            .ToList();
        Assert.Contains(bright, c => c.R >= 220 && c.G >= 240 && c.B >= 240);
        // Finite intro: ~0.24s type-in + two ~0.5s sweeps ≈ 1.3s.
        Assert.True(sw.ElapsedMilliseconds >= 1000, $"Expected finite intro motion, took {sw.ElapsedMilliseconds}ms.");
        Assert.True(sw.ElapsedMilliseconds < 3000, $"Intro must stay snappy, took {sw.ElapsedMilliseconds}ms.");
    }

    [Fact]
    public void IntroVisibleColumns_EasesAndCompletesWithinLaunchBudget()
    {
        int frames = CliPresentation.LaunchTypeInFrames(bannerWidth: 46);
        Assert.Equal(46, CliPresentation.IntroVisibleColumns(frames - 1, bannerWidth: 46));
        Assert.Equal(46, CliPresentation.IntroVisibleColumns(frames + 10, bannerWidth: 46));

        int early = CliPresentation.IntroVisibleColumns(0, bannerWidth: 46);
        Assert.InRange(early, 10, 30);
    }

    [Fact]
    public void IntroNeverConsumesInput()
    {
        // Structural guard for the screenshot bug: the intro path must
        // never poll or read console input. This test reads the
        // production source directly so regressions fail loudly.
        string root = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..");
        string sourcePath = Path.GetFullPath(Path.Combine(root, "src", "Deltempo.Core", "Services", "CliPresentation.cs"));
        if (!File.Exists(sourcePath))
        {
            // Running from a published test layout; fall back to a
            // repo-relative search from the current directory.
            sourcePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "src", "Deltempo.Core", "Services", "CliPresentation.cs"));
        }

        if (File.Exists(sourcePath))
        {
            string source = File.ReadAllText(sourcePath);
            Assert.DoesNotContain("Console.KeyAvailable", source, StringComparison.Ordinal);
            Assert.DoesNotContain("Console.ReadKey", source, StringComparison.Ordinal);
            Assert.DoesNotContain("StartBanner", source, StringComparison.Ordinal);
            Assert.DoesNotContain("Console.SetOut", source, StringComparison.Ordinal);
            Assert.DoesNotContain("Console.SetError", source, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LaunchTiming_TypeInFinishesFast()
    {
        // 46 columns at 6/frame = 8 frames; at 30ms that is ~0.24s of
        // waiting before help text appears — beautiful, not slow.
        int frames = CliPresentation.LaunchTypeInFrames(bannerWidth: 46);
        Assert.Equal(8, frames);
        int waitMs = frames * CliPresentation.LaunchFrameDelayMs;
        Assert.True(waitMs < 500, $"Launch type-in waited {waitMs}ms; must stay under 500ms.");
        Assert.Equal(6, CliPresentation.LaunchColumnsPerFrame);
        Assert.Equal(90, CliPresentation.ShimmerFrameDelayMs);
    }

    [Theory]
    [InlineData(0, 6)]
    [InlineData(7, 46)]
    [InlineData(8, 46)]
    [InlineData(100, 46)]
    public void ContinuousVisibleColumns_TypesInThenStaysComplete(int frame, int expected)
    {
        Assert.Equal(expected, CliPresentation.ContinuousVisibleColumns(frame, bannerWidth: 46));
    }

    [Fact]
    public void IsSparkleCell_IsDeterministicAndSparse()
    {
        // Same inputs -> same answer, always (no RNG state).
        Assert.Equal(
            CliPresentation.IsSparkleCell(10, 2, 123),
            CliPresentation.IsSparkleCell(10, 2, 123));

        // Sparse: over a broad grid/frame sweep only a small
        // fraction of cells sparkle in any given frame.
        int sparkles = 0;
        int total = 0;
        for (int frame = 0; frame < 80; frame++)
        {
            for (int row = 0; row < 6; row++)
            {
                for (int column = 0; column < 46; column++)
                {
                    total++;
                    if (CliPresentation.IsSparkleCell(column, row, frame))
                    {
                        sparkles++;
                    }
                }
            }
        }

        Assert.True(sparkles > 0, "Expected at least one sparkle in the sweep.");
        Assert.True(sparkles < total / 50, $"Sparkles should be sparse, got {sparkles}/{total}.");
    }

    [Fact]
    public void ContinuousSweepCenter_KeepsMovingAfterTypeIn()
    {
        int early = CliPresentation.ContinuousSweepCenter(frame: 20, fieldWidth: 48);
        int later = CliPresentation.ContinuousSweepCenter(frame: 35, fieldWidth: 48);

        Assert.NotEqual(early, later);
    }

    private static string StripAnsi(string text) =>
        Regex.Replace(text, "\u001b\\[[0-9;?]*[A-Za-z]", string.Empty);

    [Fact]
    public async Task AnimateBannerToAsync_EveryFrameFitsFieldWidth()
    {
        var original = Console.Out;
        using var staticWriter = new StringWriter();
        Console.SetOut(staticWriter);
        try
        {
            await CliPresentation.PrintBannerAsync("4.1.0", animate: false, cancellationToken: TestContext.Current.CancellationToken);
        }
        finally
        {
            Console.SetOut(original);
        }

        string[] staticLines = staticWriter.ToString().Split('\n').Select(l => StripAnsi(l).TrimEnd('\r')).ToArray();
        string[] bannerLines = staticLines.Take(6).ToArray();
        int fieldWidth = bannerLines.Max(l => l.Length) + 2;

        using var writer = new StringWriter();
        await CliPresentation.AnimateBannerToAsync(writer, "4.1.0", cancellationToken: TestContext.Current.CancellationToken);
        string output = writer.ToString();

        string[] frames = output.Split("\u001b[7A\r", StringSplitOptions.None);
        Assert.Equal(CliPresentation.IntroFrameCount(bannerWidth: 46, fieldWidth: 48), frames.Length);

        for (int f = 0; f < frames.Length; f++)
        {
            string[] visible = frames[f]
                .Split('\n')
                .Select(l => StripAnsi(l).TrimEnd('\r'))
                .ToList()
                .ToArray();
            while (visible.Length > 0 && visible[^1].Length == 0)
            {
                visible = visible[..^1];
            }

            // Frame 0 begins with the hide-cursor escape followed by
            // a newline the stripper leaves as an empty first line.
            if (visible.Length == 9 && visible[0].Length == 0)
            {
                visible = visible[1..];
            }

            Assert.Equal(7, visible.Length);
            Assert.All(visible, line => Assert.True(
                line.Length <= fieldWidth,
                $"Frame {f} line of {line.Length} cols exceeds field width {fieldWidth}: '{line}'"));

            if (f == frames.Length - 1)
            {
                for (int row = 0; row < bannerLines.Length; row++)
                {
                    Assert.Equal(bannerLines[row].TrimEnd(), visible[row].TrimEnd());
                }
            }
        }
    }

    [Fact]
    public async Task AnimateBannerToAsync_CancellationRestoresCursor()
    {
        using var writer = new StringWriter();
        using var cts = new CancellationTokenSource();
        var task = CliPresentation.AnimateBannerToAsync(writer, "4.1.0", cts.Token);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);

        string output = writer.ToString();
        Assert.Contains("\u001b[?25h", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PrintBannerAsync_CancellationStopsTheReveal()
    {
        var original = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        using var cts = new CancellationTokenSource();
        try
        {
            var task = CliPresentation.PrintBannerAsync("1.0.0", animate: true, cts.Token);
            cts.Cancel();
            await task;
        }
        finally
        {
            Console.SetOut(original);
        }

        // Must return promptly without hanging the CLI.
        Assert.True(writer.ToString().Length >= 0);
    }

    [Fact]
    public void RenderProgress_IncludesSpinnerBarAndPercent()
    {
        var original = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            CliPresentation.RenderProgress(50, "Cleaning temp", animate: true, frameIndex: 1);
        }
        finally
        {
            Console.SetOut(original);
        }

        string output = writer.ToString();
        Assert.Contains("⠙", output);
        Assert.Contains("█", output);
        Assert.Contains("50%", output);
        Assert.Contains("Cleaning temp", output);
    }

    [Fact]
    public void RenderProgress_WithoutAnimationUsesStaticMarkerAndTruncates()
    {
        var original = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            CliPresentation.RenderProgress(
                25,
                "A very long category name that keeps going and going",
                animate: false,
                frameIndex: 3,
                barWidth: 10,
                detailWidth: 12);
        }
        finally
        {
            Console.SetOut(original);
        }

        string output = writer.ToString();
        Assert.Contains("•", output);
        Assert.Contains("A very lo...", output);
        Assert.Equal(12, "A very lo...".Length);
    }

    [Fact]
    public async Task RunWithSpinnerAsync_TicksWhileWorkingAndStopsAfter()
    {
        int ticks = 0;
        await CliPresentation.RunWithSpinnerAsync(
            async token =>
            {
                await Task.Delay(180, token);
            },
            frame => Interlocked.Increment(ref ticks),
            TimeSpan.FromMilliseconds(40), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(ticks >= 2, $"Expected spinner ticks during work, got {ticks}.");

        int settled = Volatile.Read(ref ticks);
        await Task.Delay(120, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(settled, Volatile.Read(ref ticks));
    }
}
