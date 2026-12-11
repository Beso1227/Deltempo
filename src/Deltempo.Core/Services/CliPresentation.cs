using System;
using System.Collections.Generic;
using System.IO;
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
    /// The DELTEMPO block banner. When animation is enabled on a
    /// wide-enough interactive terminal, a bright sweep travels
    /// across the letters while an echo outline shifts behind them;
    /// the fieldset is redrawn in place for about 1.2 seconds and
    /// then settles into the final static banner. When animation
    /// is disabled (or the terminal is too narrow), the banner is
    /// printed once, immediately, exactly as before.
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

        string tagline = $"       D E L T E M P O - Windows Cleaner and Memory Optimizer (v{version})";

        // Animated frames are fieldWidth (banner + max echo offset)
        // wide, and the tagline must fit too; +2 is the safety margin
        // so a line exactly filling the terminal never wraps.
        int requiredWidth = Math.Max(lines.Max(static l => l.Length) + 3, tagline.Length) + 2;
        bool canAnimate = animate;
        try
        {
            canAnimate = animate && Console.WindowWidth >= requiredWidth;
        }
        catch (Exception)
        {
            // A headless/test console may not report a width; the
            // static banner below is the safe rendering.
            canAnimate = false;
        }

        if (!canAnimate)
        {
            PrintStaticBanner(lines, version);
            return;
        }

        try
        {
            await AnimateBannerAsync(lines, version, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C during the intro: leave the last fully drawn
            // frame on screen and continue into the help text.
            try { Console.ResetColor(); Console.WriteLine(); }
            catch { }
        }
        catch (Exception)
        {
            // Redrawing is decorative. If the terminal refuses cursor
            // movement mid-animation, restore colour and continue;
            // any frames already drawn remain readable.
            try { Console.ResetColor(); }
            catch { }
        }
    }

    private static void PrintStaticBanner(string[] lines, string version)
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        foreach (string line in lines)
        {
            Console.WriteLine(line);
        }

        Console.ForegroundColor = ConsoleColor.DarkCyan;
        Console.WriteLine($"       D E L T E M P O - Windows Cleaner and Memory Optimizer (v{version})\n");
        Console.ResetColor();
    }

    private const string AnsiReset = "\u001b[0m";
    private const string AnsiHideCursor = "\u001b[?25l";
    private const string AnsiShowCursor = "\u001b[?25h";

    /// <summary>
    /// Test seam: renders the animated frame sequence (sixteen frames
    /// at 75 ms, ~1.2 s; sweep travels left-to-right, echo offset
    /// follows a small triangle wave, final frame settles without
    /// echo) to an explicit writer instead of the console, so the
    /// redraw contract can be asserted on a headless host. Production
    /// code uses <see cref="PrintBannerAsync"/>, which gates on
    /// terminal width. Both paths share <see cref="RenderBannerFramesAsync"/>.
    /// </summary>
    internal static async Task AnimateBannerToAsync(
        TextWriter output,
        string version,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        string tagline = $"       D E L T E M P O - Windows Cleaner and Memory Optimizer (v{version})";

        await output.WriteAsync(AnsiHideCursor).ConfigureAwait(false);
        try
        {
            await RenderBannerFramesAsync(output, tagline, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await output.WriteAsync(AnsiShowCursor).ConfigureAwait(false);
            await output.WriteAsync(AnsiReset).ConfigureAwait(false);
        }
    }

    private static async Task AnimateBannerAsync(string[] lines, string version, CancellationToken cancellationToken)
    {
        string tagline = $"       D E L T E M P O - Windows Cleaner and Memory Optimizer (v{version})";

        Console.Write(AnsiHideCursor);
        try
        {
            await RenderBannerFramesAsync(
                Console.Out,
                tagline,
                cancellationToken,
                lines).ConfigureAwait(false);
        }
        finally
        {
            Console.Write(AnsiShowCursor);
            Console.ResetColor();
        }
    }

    private static readonly string[] DefaultBannerLines =
    {
        "  ██████╗ ███████╗██╗  ████████╗███████╗███╗   ███╗██████╗  ██████╗ ",
        "  ██╔══██╗██╔════╝██║  ╚══██╔══╝██╔════╝████╗ ████║██╔══██╗██╔═══██╗",
        "  ██║  ██║█████╗  ██║     ██║   █████╗  ██╔████╔██║██████╔╝██║   ██║",
        "  ██║  ██║██╔══╝  ██║     ██║   ██╔══╝  ██║╚██╔╝██║██╔═══╝ ██║   ██║",
        "  ██████╔╝███████╗███████╗██║   ███████╗██║ ╚═╝ ██║██║     ╚██████╔╝",
        "  ╚═════╝ ╚══════╝╚══════╝╚═╝   ╚══════╝╚═╝     ╚═╝╚═╝      ╚═════╝ ",
    };

    private static async Task RenderBannerFramesAsync(
        TextWriter output,
        string tagline,
        CancellationToken cancellationToken,
        string[]? lines = null)
    {
        lines ??= DefaultBannerLines;
        const int frames = 16;
        int bannerWidth = lines.Max(static l => l.Length);
        int fieldWidth = bannerWidth + 3;
        // Rows actually written per frame: banner rows + tagline.
        // The redraw must climb exactly this many rows; climbing
        // only the banner rows was the second half of the bug.
        int rowsPerFrame = lines.Length + 1;

        bool firstFrame = true;
        for (int frame = 0; frame < frames; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool isFinal = frame == frames - 1;

            if (!firstFrame)
            {
                await output.WriteAsync($"\u001b[{rowsPerFrame}A\r").ConfigureAwait(false);
            }

            int sweepCenter = (int)Math.Round((frame / (double)(frames - 1)) * (fieldWidth + 24)) - 12;
            int echoOffset = isFinal ? 0 : EchoOffsetForFrame(frame);

            for (int row = 0; row < lines.Length; row++)
            {
                string composed = ComposeBannerLine(lines[row], sweepCenter, echoOffset, isFinal, fieldWidth);
                await output.WriteLineAsync(composed).ConfigureAwait(false);
            }

            string fittedTagline = tagline.Length > fieldWidth ? tagline[..fieldWidth] : tagline.PadRight(fieldWidth);
            await output.WriteLineAsync("\u001b[36m" + fittedTagline + AnsiReset).ConfigureAwait(false);

            firstFrame = false;
            if (!isFinal)
            {
                await Task.Delay(75, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Composes ONE field-width line: the echo copy shifted right
    /// by <paramref name="echoOffset"/> underneath, the sweep-styled
    /// main copy on top. Main ink always wins; echo ink shows only
    /// where the main copy has spaces — the shadow peeking out
    /// from behind the letters, exactly as intended. The previous
    /// version concatenated echo + main, doubling the width and
    /// wrapping every row into the mess in the bug report.
    /// </summary>
    private static string ComposeBannerLine(
        string line,
        int sweepCenter,
        int echoOffset,
        bool isFinal,
        int fieldWidth)
    {
        // Cell array guarantees exactly fieldWidth visible columns in
        // every frame, including the settled one (echoOffset 0): the
        // previous shortcut padded the ANSI-styled string, whose
        // length counts escape bytes, not visible columns.
        var cells = new (char Ch, string? Style)[fieldWidth];
        for (int i = 0; i < fieldWidth; i++)
        {
            cells[i] = (' ', null);
        }

        // Echo layer (dim teal), shifted right.
        for (int column = 0; column < line.Length; column++)
        {
            int target = column + echoOffset;
            char c = line[column];
            if (target < fieldWidth && c != ' ')
            {
                cells[target] = (c, "\u001b[38;2;20;110;120m");
            }
        }

        // Main layer on top; spaces stay transparent so the echo shows.
        for (int column = 0; column < line.Length && column < fieldWidth; column++)
        {
            char c = line[column];
            if (c != ' ')
            {
                cells[column] = (c, SweepStyleFor(column, sweepCenter, isFinal));
            }
        }

        var builder = new System.Text.StringBuilder();
        string? active = null;
        foreach (var (ch, style) in cells)
        {
            if (!string.Equals(style, active, StringComparison.Ordinal))
            {
                builder.Append(style ?? AnsiReset);
                active = style;
            }

            builder.Append(ch);
        }

        if (active != null)
        {
            builder.Append(AnsiReset);
        }

        return builder.ToString();
    }

    private static string SweepStyleFor(int column, int sweepCenter, bool isFinal)
    {
        if (isFinal)
        {
            return "\u001b[36m";
        }

        int distance = Math.Abs(column - sweepCenter);
        return distance <= 3 ? "\u001b[97m" : distance <= 9 ? "\u001b[96m" : "\u001b[36m";
    }

    /// <summary>Triangle wave 1→2→3→2→1… so the echo visibly drifts and returns.</summary>
    private static int EchoOffsetForFrame(int frame)
    {
        int phase = frame % 4;
        return phase switch
        {
            0 => 1,
            1 => 2,
            2 => 3,
            _ => 2,
        };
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
