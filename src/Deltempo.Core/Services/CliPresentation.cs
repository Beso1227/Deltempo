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
    /// Plays the finite Slant banner intro on the calling thread:
    /// a fast eased type-in, two Ocean shimmer sweeps, and a calm
    /// settle — then returns. Nothing runs in the background, no
    /// input is ever polled or consumed, and no console writer is
    /// swapped, so user keystrokes can never be stolen or
    /// interleaved with output. When animation is unavailable,
    /// prints the completed plain banner once, with zero escapes.
    /// </summary>
    public static async Task PlayBannerIntroAsync(string version, bool animate, CancellationToken cancellationToken = default)
    {
        string[] lines = SlantBannerLines;
        string tagline = $"Windows Cleaner and Memory Optimizer (v{version})";

        int requiredWidth = Math.Max(lines.Max(static l => l.Length), tagline.Length) + 4;
        bool canAnimate;
        try
        {
            canAnimate = animate
                && !Console.IsInputRedirected
                && !Console.IsOutputRedirected
                && !Console.IsErrorRedirected
                && Console.WindowWidth >= requiredWidth;
        }
        catch (Exception)
        {
            canAnimate = false;
        }

        if (!canAnimate)
        {
            PrintStaticBanner(lines, version, styled: false);
            return;
        }

        try
        {
            await RenderIntroFramesAsync(Console.Out, tagline, cancellationToken, lines).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { Console.ResetColor(); Console.WriteLine(); }
            catch { }
        }
        catch (Exception)
        {
            try { Console.ResetColor(); }
            catch { }
        }
    }

    /// <summary>
    /// Compatibility wrapper kept for existing callers/tests. It now
    /// awaits the complete finite intro instead of leaving a
    /// background shimmer running concurrently with foreground text.
    /// </summary>
    public static Task PrintBannerAsync(string version, bool animate, CancellationToken cancellationToken = default)
    {
        return PlayBannerIntroAsync(version, animate, cancellationToken);
    }

    private static void PrintStaticBanner(string[] lines, string version, bool styled)
    {
        if (!styled)
        {
            foreach (string line in lines)
            {
                Console.WriteLine(line.TrimEnd());
            }

            Console.WriteLine($"       Windows Cleaner and Memory Optimizer (v{version})\n");
            return;
        }

        int fieldWidth = lines.Max(static l => l.Length);
        int gradientWidth = lines.Max(static l => LastNonSpaceIndex(l) + 1);
        foreach (string line in lines)
        {
            string trimmed = line.TrimEnd();
            Console.WriteLine(StyleOceanLine(trimmed, trimmed.Length, 0, fieldWidth, int.MinValue, gradientWidth));
        }

        Console.ForegroundColor = ConsoleColor.DarkCyan;
        Console.WriteLine($"       Windows Cleaner and Memory Optimizer (v{version})\n");
        Console.ResetColor();
    }

    /// <summary>
    /// The six-row FIGlet/Slant rendering used by ascii-magic.com
    /// for lowercase "deltempo". Trailing spaces are trimmed by the
    /// rendering pipeline; internal spacing is significant.
    /// </summary>
    private static readonly string[] SlantBannerLines =
    {
        @"       __     ____",
        @"  ____/ /__  / / /____  ____ ___  ____  ____",
        @" / __  / _ \/ / __/ _ \/ __ `__ \/ __ \/ __ \",
        @"/ /_/ /  __/ / /_/  __/ / / / / / /_/ / /_/ /",
        @"\__,_/\___/_/\__/\___/_/ /_/ /_/ .___/\____/",
        @"                              /_/",
    };

    private const string AnsiReset = "\u001b[0m";
    private const string AnsiHideCursor = "\u001b[?25l";
    private const string AnsiShowCursor = "\u001b[?25h";

    /// <summary>
    /// Test seam: renders the finite intro frames to an explicit
    /// writer instead of the console, so the redraw contract can be
    /// asserted on a headless host. Production code uses
    /// <see cref="PlayBannerIntroAsync"/>, which gates on terminal
    /// width and plays synchronously before any other output.
    /// </summary>
    internal static async Task AnimateBannerToAsync(
        TextWriter output,
        string version,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        string tagline = $"Windows Cleaner and Memory Optimizer (v{version})";

        await output.WriteAsync(AnsiHideCursor, cancellationToken).ConfigureAwait(false);
        try
        {
            await RenderBannerFramesAsync(
                output,
                tagline,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Cursor restore must run even when cancelled: explicit None.
            await output.WriteAsync($"\r{AnsiShowCursor}", CancellationToken.None).ConfigureAwait(false);
            await output.WriteAsync(AnsiReset, CancellationToken.None).ConfigureAwait(false);
            await output.WriteLineAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static async Task RenderBannerFramesAsync(
        TextWriter output,
        string tagline,
        CancellationToken cancellationToken,
        string[]? lines = null,
        int? maxFrames = null)
    {
        lines ??= SlantBannerLines;
        int bannerWidth = lines.Max(static l => l.Length);
        int fieldWidth = Math.Max(bannerWidth, tagline.Length) + 2;
        int rowsPerFrame = lines.Length + 1;
        int gradientWidth = lines.Max(static l => LastNonSpaceIndex(l.TrimEnd()) + 1);
        int totalFrames = maxFrames ?? IntroFrameCount(bannerWidth, fieldWidth);

        bool firstFrame = true;
        for (int frame = 0; frame < totalFrames; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool isFinal = frame == totalFrames - 1;

            if (!firstFrame)
            {
                await output.WriteAsync($"\u001b[{rowsPerFrame}A\r").ConfigureAwait(false);
            }

            int visibleColumns = IntroVisibleColumns(frame, bannerWidth);
            int sweepCenter = isFinal ? int.MinValue : IntroSweepCenter(frame, bannerWidth, fieldWidth);

            for (int row = 0; row < lines.Length; row++)
            {
                string composed = StyleOceanLine(
                    lines[row].TrimEnd(),
                    visibleColumns,
                    row,
                    fieldWidth,
                    sweepCenter,
                    gradientWidth,
                    frame);
                await output.WriteLineAsync(composed).ConfigureAwait(false);
            }

            string fittedTagline = "       " + tagline;
            fittedTagline = fittedTagline.Length > fieldWidth
                ? fittedTagline[..fieldWidth]
                : fittedTagline.PadRight(fieldWidth);
            await output.WriteLineAsync("\u001b[38;2;58;123;213m" + fittedTagline + AnsiReset).ConfigureAwait(false);

            firstFrame = false;
            if (!isFinal)
            {
                int delayMs = frame + 1 < LaunchTypeInFrames(bannerWidth) ? LaunchFrameDelayMs : ShimmerFrameDelayMs;
                await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task RenderIntroFramesAsync(
        TextWriter output,
        string tagline,
        CancellationToken cancellationToken,
        string[] lines)
    {
        await output.WriteAsync(AnsiHideCursor, cancellationToken).ConfigureAwait(false);
        try
        {
            await RenderBannerFramesAsync(output, tagline, cancellationToken, lines).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                // Cursor restore must run even when cancelled: explicit None.
                await output.WriteAsync($"\r{AnsiShowCursor}", CancellationToken.None).ConfigureAwait(false);
                await output.WriteAsync(AnsiReset, CancellationToken.None).ConfigureAwait(false);
                await output.WriteLineAsync(CancellationToken.None).ConfigureAwait(false);
                await output.FlushAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch { }
        }
    }

    internal static int IntroFrameCount(int bannerWidth, int fieldWidth)
    {
        return LaunchTypeInFrames(bannerWidth) + SweepFrames(fieldWidth, sweeps: 2);
    }

    internal static int SweepFrames(int fieldWidth, int sweeps)
    {
        // One sweep = 12 frames at 90ms ≈ 1.1s… too slow for an intro.
        // Use 8 frames/sweep (~0.72s) so two sweeps finish in ~1.4s.
        return 8 * Math.Max(1, sweeps);
    }

    internal static int IntroVisibleColumns(int frame, int bannerWidth)
    {
        // Eased type-in: reveals quickly at first, decelerates into
        // the final columns so the word lands instead of snapping.
        int frames = LaunchTypeInFrames(bannerWidth);
        if (frame >= frames - 1)
        {
            return bannerWidth;
        }

        double progress = (frame + 1) / (double)frames;
        double eased = 1.0 - Math.Pow(1.0 - progress, 3.0);
        return Math.Clamp((int)Math.Round(eased * bannerWidth), 0, bannerWidth);
    }

    internal static int IntroSweepCenter(int frame, int bannerWidth, int fieldWidth)
    {
        int sweepFrame = Math.Max(0, frame - LaunchTypeInFrames(bannerWidth));
        int framesPerSweep = SweepFrames(fieldWidth, sweeps: 1);
        int within = framesPerSweep <= 0 ? 0 : sweepFrame % framesPerSweep;
        double phase = framesPerSweep <= 0 ? 0 : within / (double)framesPerSweep;
        // Ease in-out across the field with a 12-column lead/tail so
        // the comet enters and leaves cleanly between sweeps.
        double eased = 0.5 - (0.5 * Math.Cos(phase * Math.PI));
        return (int)Math.Round((eased * (fieldWidth + 24)) - 12);
    }

    /// <summary>Frame interval while the banner is writing itself in (~0.24s total).</summary>
    internal const int LaunchFrameDelayMs = 30;

    /// <summary>Frame interval for the endless post-type-in shimmer.</summary>
    internal const int ShimmerFrameDelayMs = 90;

    /// <summary>Columns revealed per launch frame: the 46-column word lands in ~8 frames.</summary>
    internal const int LaunchColumnsPerFrame = 6;

    internal static int LaunchTypeInFrames(int bannerWidth)
    {
        return Math.Max(1, (int)Math.Ceiling(bannerWidth / (double)LaunchColumnsPerFrame));
    }

    internal static int ContinuousVisibleColumns(int frame, int bannerWidth)
    {
        // Snappy writing animation: reveal a chunky slice per frame so
        // the whole word lands in well under half a second, then stay
        // fully visible forever (the shimmer keeps moving on top).
        return Math.Clamp((frame + 1) * LaunchColumnsPerFrame, 0, bannerWidth);
    }

    internal static int ContinuousSweepCenter(int frame, int fieldWidth)
    {
        // Kept for compatibility with older tests/callers: a smooth
        // eased shimmer position that eases in-out across the field
        // and loops, starting only after the type-in completes.
        int typeFrames = LaunchTypeInFrames(fieldWidth);
        int afterType = Math.Max(0, frame - typeFrames);
        int cycle = Math.Max(1, fieldWidth + 24);
        double phase = (afterType * 3 % cycle) / (double)cycle;
        double eased = 0.5 - (0.5 * Math.Cos(phase * Math.PI * 2.0));
        return (int)Math.Round((eased * (fieldWidth + 24)) - 12);
    }

    internal static string StyleOceanLine(
        string line,
        int visibleColumns,
        int row,
        int fieldWidth,
        int shimmerCenter,
        int? gradientWidth = null,
        int frame = 0)
    {
        int visible = Math.Clamp(visibleColumns, 0, line.Length);
        int effectiveGradientWidth = gradientWidth ?? Math.Max(1, fieldWidth - 2);
        var builder = new System.Text.StringBuilder();
        string? active = null;

        for (int column = 0; column < fieldWidth; column++)
        {
            char c = column < visible ? line[column] : ' ';
            string? style = null;
            if (c != ' ')
            {
                style = OceanStyleFor(column, row, effectiveGradientWidth, shimmerCenter, frame);
            }

            if (!string.Equals(style, active, StringComparison.Ordinal))
            {
                builder.Append(style ?? AnsiReset);
                active = style;
            }

            builder.Append(c);
        }

        if (active != null)
        {
            builder.Append(AnsiReset);
        }

        return builder.ToString();
    }

    private static int LastNonSpaceIndex(string line)
    {
        for (int i = line.Length - 1; i >= 0; i--)
        {
            if (line[i] != ' ')
            {
                return i;
            }
        }

        return -1;
    }

    internal static bool IsSparkleCell(int column, int row, int frame)
    {
        // Deterministic pseudo-random sparkle field: a cell lights up
        // for one frame every ~3 seconds, seeded by position+time so
        // the twinkle walks across the logo without any RNG state.
        unchecked
        {
            uint hash = (uint)((column * 374761393) ^ (row * 668265263) ^ (frame * 2246822519));
            hash = (hash ^ (hash >> 13)) * 1274126177u;
            hash ^= hash >> 16;
            int cycle = frame / 40;
            uint cycleHash = (uint)((column * 2246822519) ^ (row * 3266489917) ^ (cycle * 668265263));
            cycleHash = (cycleHash ^ (cycleHash >> 13)) * 1274126177u;
            cycleHash ^= cycleHash >> 16;
            return (hash % 997) < 3 && (int)(cycleHash % 40) == frame % 40;
        }
    }

    private static string OceanStyleFor(int column, int row, int gradientWidth, int shimmerCenter, int frame = 0)
    {
        // The gradient spans to the banner's rightmost GLYPH, not to
        // the padded field edge: mapping it to fieldWidth meant the
        // pure #00f5a0 endpoint fell on padding and never landed on
        // a letter — the right edge stayed blue (the exact defect in
        // the user's screenshot: blue->cyan, never reaching green).
        double t = gradientWidth <= 1 ? 0 : Math.Clamp(column / (double)(gradientWidth - 1), 0, 1);

        // Gentle colour flow: the whole Ocean gradient breathes
        // left-right over ~4 seconds so the logo feels alive even
        // when the shimmer band is elsewhere.
        double flow = Math.Sin((frame * 0.11) + (t * Math.PI * 2.0)) * 0.08;
        var baseColor = BlendOcean(Math.Clamp(t + flow, 0, 1));

        // Vertical wave: rows brighten in a slow travelling pulse so
        // the letters feel like they are floating, not pasted on.
        double wave = 0.5 + (0.5 * Math.Sin((frame * 0.16) - (row * 0.85)));
        baseColor = Blend(baseColor, (255, 255, 255), wave * 0.10);

        // Sparse deterministic sparkles: a few glyphs flare near-white
        // in rotating hash-selected cells — starlight on the letters.
        if (IsSparkleCell(column, row, frame))
        {
            baseColor = Blend(baseColor, (255, 255, 255), 0.92);
        }

        // Guard the sentinel before subtracting: Math.Abs(int.MinValue)
        // overflows. shimmerCenter == int.MinValue means "no shimmer"
        // (the static banner) and must skip the highlight entirely.
        if (shimmerCenter != int.MinValue)
        {
            long delta = (long)column - shimmerCenter;
            long distance = Math.Abs(delta);
            if (distance <= 2)
            {
                baseColor = Blend(baseColor, (255, 255, 255), 0.85);
            }
            else if (distance <= 7)
            {
                baseColor = Blend(baseColor, (210, 250, 255), 0.45);
            }
        }

        return $"\u001b[38;2;{baseColor.R};{baseColor.G};{baseColor.B}m";
    }

    private static (int R, int G, int B) BlendOcean(double t)
    {
        // ascii-magic Ocean: #00d2ff -> #3a7bd5 -> #00f5a0.
        if (t <= 0.5)
        {
            return Blend((0, 210, 255), (58, 123, 213), t * 2);
        }

        return Blend((58, 123, 213), (0, 245, 160), (t - 0.5) * 2);
    }

    private static (int R, int G, int B) Blend(
        (int R, int G, int B) from,
        (int R, int G, int B) to,
        double amount)
    {
        double clamped = Math.Clamp(amount, 0, 1);
        int Channel(int a, int b) => (int)Math.Round(a + ((b - a) * clamped));
        return (Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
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
        ArgumentNullException.ThrowIfNull(detail);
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
