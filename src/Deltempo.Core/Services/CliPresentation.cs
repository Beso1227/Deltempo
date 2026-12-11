using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace WinTempCleaner.Services;

/// <summary>
/// decides whether decorative CLI animation may run. Anything
/// machine-consumed (JSON extractions, silent mode, redirected or
/// piped output, NO_COLOR, --no-anim) turns it off completely, so
/// scripted and assistive use sees exactly the plain output.
/// </summary>
public static class CliPresentation
{
    private static readonly string[] MachineFlags = { "--json", "-j", "--silent", "-s", "--no-anim" };

    public static bool ShouldAnimate(string[] args, bool isOutputRedirected, string? noColorValue)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Any(a => MachineFlags.Contains(a, StringComparer.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (isOutputRedirected || !string.IsNullOrEmpty(noColorValue))
        {
            return false;
        }

        return true;
    }

    public static bool ShouldAnimate(string[] args)
    {
        return ShouldAnimate(args, Console.IsOutputRedirected, Environment.GetEnvironmentVariable("NO_COLOR"));
    }

    /// <summary>Four braille spinner frames cycling through the DELTEMPO sweep.</summary>
    private static readonly char[] SpinnerFrames = { '⠋', '⠙', '⠹', '⠸' };

    /// <summary>
    /// The DELTEMPO block banner, revealed line-by-line with a short
    /// pause between rows when animating. A no-op (returns
    /// immediately) when animation is disabled, so callers can use
    /// it unconditionally.
    /// </summary>
    public static async Task PrintBannerAsync(string version, bool animate, CancellationToken cancellationToken = default)
    {
        string[] lines =
        {
            "  ██████╗ ███████╗██╗  ████████╗███████╗███╗   ███╗██████╗  ██████╗ ",
            "  ██╔══██╗██╔════╝██║  ╚══██╔══╝██╔════╝████╗ ████║██╔══██╗██╔═══██╗",
            "  ██║  ██║█████╗  ██║     ██║   █████╗  ██╔████╔██║██████╔╝██║   ██║",
            "  ██║  ██║██╔══╝  ██║     ██║   ██╔══╝  ██║╚██╔╝██║██╔═══╝ ██║   ██║",
            "  ██████╔╝███████╗███████╗██║   ███████╗██║ ╚═╝ ██║██║     ╚██████╔╝",
            "  ╚═════╝ ╚══════╝╚══════╝╚═╝   ╚══════╝╚═╝     ╚═╝╚═╝      ╚═════╝ ",
        };

        foreach (string line in lines)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine(line);
            Console.ResetColor();
            if (animate)
            {
                try
                {
                    await Task.Delay(45, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        Console.ForegroundColor = ConsoleColor.DarkCyan;
        Console.WriteLine($"       D E L T E M P O - Windows Cleaner and Memory Optimizer (v{version})\n");
        Console.ResetColor();
    }

    /// <summary>
    /// One in-place progress line: spinner frame (animated) or a
    /// static marker (not), a filled/segmented bar, percentage, and
    /// a detail label padded to a fixed width so redraws don't smear.
    /// </summary>
    public static void RenderProgress(
        double percent,
        string detail,
        bool animate,
        int frameIndex,
        int barWidth = 24,
        int detailWidth = 48)
    {
        int filled = (int)Math.Clamp(Math.Round(percent / 100.0 * barWidth), 0, barWidth);
        string bar = new string('█', filled) + new string('░', Math.Max(0, barWidth - filled));
        char spinner = animate
            ? SpinnerFrames[Math.Abs(frameIndex % SpinnerFrames.Length)]
            : '•';
        string safeDetail = detail.Length > detailWidth
            ? detail[..Math.Max(0, detailWidth - 3)] + "..."
            : detail;
        Console.Write($"\r  {spinner} [{bar}] {percent,3:0}% | {safeDetail.PadRight(detailWidth)}");
    }

    /// <summary>
    /// Runs <paramref name="work"/> while ticking <paramref name="onFrame"/>
    /// every interval. The ticker is cancelled when the work finishes,
    /// so animation never outlives the operation it decorates.
    /// </summary>
    public static async Task RunWithSpinnerAsync(
        Func<CancellationToken, Task> work,
        Action<int> onFrame,
        TimeSpan interval,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(onFrame);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var ticker = Task.Run(async () =>
        {
            int frame = 0;
            try
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    onFrame(frame++);
                    await Task.Delay(interval, cts.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Work finished; stop ticking.
            }
        }, cancellationToken);

        try
        {
            await work(cts.Token).ConfigureAwait(false);
        }
        finally
        {
            cts.Cancel();
            try
            {
                await ticker.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown.
            }
        }
    }
}
