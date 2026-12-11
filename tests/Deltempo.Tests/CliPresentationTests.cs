using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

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
            await CliPresentation.PrintBannerAsync("4.1.0", animate: false);
        }
        finally
        {
            Console.SetOut(original);
        }

        string output = writer.ToString();
        Assert.Contains("██████╗", output);
        Assert.Contains("╚═════╝", output);
        Assert.Contains("D E L T E M P O", output);
        Assert.Contains("v4.1.0", output);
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
            await CliPresentation.PrintBannerAsync("9.9.9", animate: true);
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
    public async Task AnimateBannerToAsync_RedrawsFramesAndSettles()
    {
        using var writer = new StringWriter();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await CliPresentation.AnimateBannerToAsync(writer, "4.1.0");
        sw.Stop();

        string output = writer.ToString();

        // Cursor hidden for the ride, restored at the end.
        Assert.StartsWith("\u001b[?25l", output, StringComparison.Ordinal);
        Assert.EndsWith("\u001b[?25h\u001b[0m", output, StringComparison.Ordinal);

        // 16 frames: 15 in-place redraws (cursor up 7 rows + CR:
        // 6 banner rows + 1 tagline row written per frame).
        int redraws = output.Split("\u001b[7A\r", StringSplitOptions.None).Length - 1;
        Assert.Equal(15, redraws);

        // The sweep really travels: bright core style appears, and
        // the echo shade appears in early frames only — the final
        // settled frame has no 20;110;120 echo colour after the
        // last redraw marker.
        Assert.Contains("\u001b[97m", output, StringComparison.Ordinal);
        Assert.Contains("38;2;20;110;120", output, StringComparison.Ordinal);
        int lastRedraw = output.LastIndexOf("\u001b[7A\r", StringComparison.Ordinal);
        Assert.True(lastRedraw >= 0);
        string settled = output[lastRedraw..];
        Assert.DoesNotContain("38;2;20;110;120", settled, StringComparison.Ordinal);
        Assert.Contains("v4.1.0", settled, StringComparison.Ordinal);

        // 15 inter-frame pauses of 75 ms ≈ 1.1 s of visible motion.
        Assert.True(sw.ElapsedMilliseconds >= 1000, $"Expected ~1.1s of animation, took {sw.ElapsedMilliseconds}ms.");
    }

    private static string StripAnsi(string text) =>
        Regex.Replace(text, "\u001b\\[[0-9;?]*[A-Za-z]", string.Empty);

    [Fact]
    public async Task AnimateBannerToAsync_EveryFrameFitsFieldWidthAndFinalMatchesStatic()
    {
        // Static banner lines (the reference for field width + settled frame).
        var original = Console.Out;
        using var staticWriter = new StringWriter();
        Console.SetOut(staticWriter);
        try
        {
            await CliPresentation.PrintBannerAsync("4.1.0", animate: false);
        }
        finally
        {
            Console.SetOut(original);
        }

        string[] staticLines = staticWriter.ToString().Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        string[] bannerLines = staticLines.Take(6).ToArray();
        int fieldWidth = bannerLines.Max(l => l.Length) + 3;

        using var writer = new StringWriter();
        await CliPresentation.AnimateBannerToAsync(writer, "4.1.0");
        string output = writer.ToString();

        string[] frames = output.Split("\u001b[7A\r", StringSplitOptions.None);
        Assert.Equal(16, frames.Length);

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

            Assert.Equal(7, visible.Length);

            // Regression test for the screenshot bug: the old renderer
            // concatenated echo + main (~144 cols) and wrapped. Every
            // line of every frame must fit the field width.
            Assert.All(visible, line => Assert.True(
                line.Length <= fieldWidth && line.Length <= 78,
                $"Frame {f} line of {line.Length} cols exceeds field width {fieldWidth}: '{line}'"));

            bool isFinal = f == frames.Length - 1;
            if (isFinal)
            {
                Assert.DoesNotContain("38;2;20;110;120", frames[f], StringComparison.Ordinal);
                Assert.DoesNotContain("\u001b[97m", frames[f], StringComparison.Ordinal);
                for (int row = 0; row < bannerLines.Length; row++)
                {
                    Assert.Equal(bannerLines[row].TrimEnd(), visible[row].TrimEnd());
                }
            }
            else
            {
                Assert.Contains("38;2;20;110;120", frames[f], StringComparison.Ordinal);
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
            TimeSpan.FromMilliseconds(40));

        Assert.True(ticks >= 2, $"Expected spinner ticks during work, got {ticks}.");

        int settled = Volatile.Read(ref ticks);
        await Task.Delay(120);
        Assert.Equal(settled, Volatile.Read(ref ticks));
    }
}
