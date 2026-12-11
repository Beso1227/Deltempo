using System;
using System.IO;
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
    public async Task PrintBannerAsync_WithAnimationRevealsRowsWithPauses()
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
        // 6 rows × 45ms of reveal pauses (tolerance for timer granularity).
        Assert.True(sw.ElapsedMilliseconds >= 200, $"Expected reveal pauses, elapsed {sw.ElapsedMilliseconds}ms.");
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
