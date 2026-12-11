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
/// <summary>
/// Handle for the continuously shimmering banner. Dispose (or
/// <see cref="StopAsync"/>) stops the background redraw loop and
/// restores the cursor; the last drawn frame remains on screen.
/// </summary>
public sealed class BannerAnimationHandle : IDisposable
{
    internal static readonly BannerAnimationHandle Completed = new(Task.CompletedTask, null, null, Task.CompletedTask);

    private readonly CancellationTokenSource? _stop;
    private readonly CancellationTokenSource? _linked;
    private int _disposed;

    internal BannerAnimationHandle(
        Task animationTask,
        CancellationTokenSource? stop,
        CancellationTokenSource? linked,
        Task? typeInCompleted = null)
    {
        AnimationTask = animationTask;
        TypeInCompleted = typeInCompleted ?? animationTask;
        _stop = stop;
        _linked = linked;
    }

    public Task AnimationTask { get; }
    public Task TypeInCompleted { get; }
    public bool IsCompleted => AnimationTask.IsCompleted;

    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            try { _stop?.Cancel(); } catch { }
        }

        try { await AnimationTask.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        finally
        {
            _stop?.Dispose();
            _linked?.Dispose();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            try { _stop?.Cancel(); } catch { }
            // Fire-and-forget cleanup; the animation task performs
            // its own restore in a finally block.
            _ = StopAsync();
        }
    }
}

/// <summary>
/// Banner-side writer: writes only while holding the shared gate,
/// and exposes the lock-free helpers the pinned loop needs (the
/// loop itself already holds the gate when calling them).
/// </summary>
internal sealed class SynchronouslyGatedWriter : TextWriter
{
    private readonly TextWriter _inner;
    private readonly object _gate;

    public SynchronouslyGatedWriter(TextWriter inner, object gate)
    {
        _inner = inner;
        _gate = gate;
    }

    public object Gate => _gate;

    public override System.Text.Encoding Encoding => _inner.Encoding;

    public void WriteLocked(string value)
    {
        _inner.Write(value);
    }

    public void WriteLineLocked(string value)
    {
        _inner.WriteLine(value);
    }

    public void FlushLocked()
    {
        _inner.Flush();
    }

    public override void Write(string? value)
    {
        lock (_gate)
        {
            if (!string.IsNullOrEmpty(value))
            {
                _inner.Write(value);
            }
        }
    }

    public override void WriteLine(string? value)
    {
        lock (_gate)
        {
            _inner.WriteLine(value);
        }
    }

    public override void Flush()
    {
        lock (_gate)
        {
            _inner.Flush();
        }
    }
}

internal sealed class PinnedForegroundWriter : TextWriter
{
    private readonly TextWriter _inner;
    private readonly object _gate;
    private readonly int _bannerRows;

    public PinnedForegroundWriter(TextWriter inner, object gate, int bannerRows)
    {
        _inner = inner;
        _gate = gate;
        _bannerRows = bannerRows;
    }

    public override System.Text.Encoding Encoding => _inner.Encoding;

    public override void Write(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        lock (_gate)
        {
            ParkCursorBelowBannerLocked();
            _inner.Write(value);
            _inner.Flush();
        }
    }

    public override void WriteLine(string? value)
    {
        lock (_gate)
        {
            ParkCursorBelowBannerLocked();
            _inner.WriteLine(value);
            _inner.Flush();
        }
    }

    public override void Flush()
    {
        lock (_gate)
        {
            _inner.Flush();
        }
    }

    private void ParkCursorBelowBannerLocked()
    {
        try
        {
            if (Console.CursorTop < _bannerRows)
            {
                Console.SetCursorPosition(0, _bannerRows);
            }
        }
        catch { }
    }
}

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
    /// Starts the continuously animated Slant banner as a background
    /// task and returns its handle without waiting for a keypress.
    /// The caller owns the handle: cancel and await it when the
    /// surrounding command finishes. Disposing the returned object
    /// also stops the animation. When animation is unavailable,
    /// prints the completed static banner immediately and returns
    /// an already-completed/no-op handle.
    /// </summary>
    public static BannerAnimationHandle StartBanner(string version, bool animate, CancellationToken cancellationToken = default)
    {
        return StartBannerPinned(version, animate, cancellationToken);
    }

    private static BannerAnimationHandle StartBannerPinned(string version, bool animate, CancellationToken cancellationToken = default)
    {
        string[] lines = SlantBannerLines;
        string tagline = $"Windows Cleaner and Memory Optimizer (v{version})";

        int requiredWidth = Math.Max(lines.Max(static l => l.Length), tagline.Length) + 4;
        bool canAnimate;
        int windowHeight;
        try
        {
            windowHeight = Console.WindowHeight;
            canAnimate = animate && !Console.IsInputRedirected && !Console.IsErrorRedirected && Console.WindowWidth >= requiredWidth && windowHeight >= 18;
        }
        catch (Exception)
        {
            windowHeight = 0;
            canAnimate = false;
        }

        if (!canAnimate)
        {
            PrintStaticBanner(lines, version, styled: false);
            return BannerAnimationHandle.Completed;
        }

        int bannerRows = lines.Length + 1;
        var gate = new object();
        TextWriter originalOut = Console.Out;
        TextWriter originalError = Console.Error;
        var bannerWriter = new SynchronouslyGatedWriter(originalOut, gate);
        var foregroundWriter = new PinnedForegroundWriter(originalOut, gate, bannerRows);
        var foregroundError = new PinnedForegroundWriter(originalError, gate, bannerRows);

        var stop = new CancellationTokenSource();
        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stop.Token);
        var typeIn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Console.SetOut(foregroundWriter);
        Console.SetError(foregroundError);

        var task = Task.Run(async () =>
        {
            try
            {
                await RunPinnedBannerAsync(
                    bannerWriter,
                    tagline,
                    linked.Token,
                    lines,
                    bannerRows,
                    typeIn).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                typeIn.TrySetResult();
            }
            finally
            {
                lock (gate)
                {
                    try
                    {
                        // Leave the settled banner pinned, show the
                        // cursor, and park it just below the reserved
                        // block before handing the writers back.
                        Console.SetCursorPosition(0, bannerRows);
                        Console.Write(AnsiShowCursor);
                        Console.ResetColor();
                        originalOut.Flush();
                    }
                    catch { }
                }

                Console.SetOut(originalOut);
                Console.SetError(originalError);
            }
        }, CancellationToken.None);
        return new BannerAnimationHandle(task, stop, linked, typeIn.Task);
    }

    private static async Task RunPinnedBannerAsync(
        SynchronouslyGatedWriter bannerWriter,
        string tagline,
        CancellationToken cancellationToken,
        string[] lines,
        int bannerRows,
        TaskCompletionSource typeIn)
    {
        int bannerWidth = lines.Max(static l => l.Length);
        int fieldWidth = Math.Max(bannerWidth, tagline.Length) + 2;
        int gradientWidth = lines.Max(static l => LastNonSpaceIndex(l.TrimEnd()) + 1);
        int typeInFrames = LaunchTypeInFrames(bannerWidth);
        bool signalled = false;

        for (int frame = 0; ; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            lock (bannerWriter.Gate)
            {
                try
                {
                    Console.SetCursorPosition(0, 0);
                }
                catch { }

                for (int row = 0; row < lines.Length; row++)
                {
                    int visible = ContinuousVisibleColumns(frame, bannerWidth);
                    int sweep = ContinuousSweepCenter(frame, fieldWidth);
                    string composed = StyleOceanLine(
                        lines[row].TrimEnd(),
                        visible,
                        row,
                        fieldWidth,
                        sweep,
                        gradientWidth,
                        frame);
                    bannerWriter.WriteLineLocked(composed);
                }

                string fittedTagline = "       " + tagline;
                fittedTagline = fittedTagline.Length > fieldWidth
                    ? fittedTagline[..fieldWidth]
                    : fittedTagline.PadRight(fieldWidth);
                bannerWriter.WriteLineLocked("\u001b[38;2;58;123;213m" + fittedTagline + AnsiReset);

                // Park directly below the pinned block so foreground
                // writes resume underneath the logo, never inside it.
                try
                {
                    Console.SetCursorPosition(0, bannerRows);
                }
                catch { }

                bannerWriter.FlushLocked();
            }

            if (!signalled && frame + 1 >= typeInFrames)
            {
                signalled = true;
                typeIn.TrySetResult();
            }

            int delayMs = frame + 1 < typeInFrames ? LaunchFrameDelayMs : ShimmerFrameDelayMs;
            await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Compatibility wrapper: starts the background banner and waits
    /// briefly for its type-in phase to complete, but never waits
    /// for Enter and never blocks the caller indefinitely. Existing
    /// callers that await this method continue into help text while
    /// the shimmer keeps running through the returned handle's task.
    /// Prefer <see cref="StartBanner"/> for new code.
    /// </summary>
    public static async Task PrintBannerAsync(string version, bool animate, CancellationToken cancellationToken = default)
    {
        BannerAnimationHandle? handle = null;
        try
        {
            handle = StartBanner(version, animate, cancellationToken);
            await handle.TypeInCompleted.ConfigureAwait(false);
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
        finally
        {
            handle?.Dispose();
        }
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
    /// Test seam: renders bounded continuous frames to an explicit
    /// writer instead of the console, so the redraw contract can be
    /// asserted on a headless host. Production code uses
    /// <see cref="StartBanner"/>, which gates on terminal width and
    /// runs the shimmer in the background until stopped.
    /// </summary>
    internal static async Task AnimateBannerToAsync(
        TextWriter output,
        string version,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        string tagline = $"Windows Cleaner and Memory Optimizer (v{version})";

        await output.WriteAsync(AnsiHideCursor).ConfigureAwait(false);
        try
        {
            await RenderBannerFramesAsync(
                output,
                tagline,
                cancellationToken,
                maxFrames: 40).ConfigureAwait(false);
        }
        finally
        {
            await output.WriteAsync(AnsiShowCursor).ConfigureAwait(false);
            await output.WriteAsync(AnsiReset).ConfigureAwait(false);
        }
    }

    private static async Task RenderBannerFramesAsync(
        TextWriter output,
        string tagline,
        CancellationToken cancellationToken,
        string[]? lines = null,
        int? maxFrames = null,
        TaskCompletionSource? typeInCompleted = null)
    {
        lines ??= SlantBannerLines;
        int bannerWidth = lines.Max(static l => l.Length);
        int fieldWidth = Math.Max(bannerWidth, tagline.Length) + 2;
        int rowsPerFrame = lines.Length + 1;
        int gradientWidth = lines.Max(static l => LastNonSpaceIndex(l.TrimEnd()) + 1);
        int typeInFrames = LaunchTypeInFrames(bannerWidth);
        bool firstFrame = true;
        bool signalledTypeIn = false;

        for (int frame = 0; maxFrames == null || frame < maxFrames.Value; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!firstFrame)
            {
                await output.WriteAsync($"\u001b[{rowsPerFrame}A\r").ConfigureAwait(false);
            }

            int visibleColumns = ContinuousVisibleColumns(frame, bannerWidth);
            int sweepCenter = ContinuousSweepCenter(frame, fieldWidth);

            for (int row = 0; row < lines.Length; row++)
            {
                string composed = StyleOceanLine(
                    lines[row].TrimEnd(),
                    visibleColumns,
                    row,
                    fieldWidth,
                    sweepCenter,
                    gradientWidth);
                await output.WriteLineAsync(composed).ConfigureAwait(false);
            }

            string fittedTagline = "       " + tagline;
            fittedTagline = fittedTagline.Length > fieldWidth
                ? fittedTagline[..fieldWidth]
                : fittedTagline.PadRight(fieldWidth);
            await output.WriteLineAsync("\u001b[38;2;58;123;213m" + fittedTagline + AnsiReset).ConfigureAwait(false);

            firstFrame = false;

            if (!signalledTypeIn && frame + 1 >= typeInFrames)
            {
                signalledTypeIn = true;
                typeInCompleted?.TrySetResult();
            }

            int delayMs = frame + 1 < typeInFrames ? LaunchFrameDelayMs : ShimmerFrameDelayMs;
            await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
        }

        typeInCompleted?.TrySetResult();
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
        int typeFrames = LaunchTypeInFrames(fieldWidth);
        int afterType = Math.Max(0, frame - typeFrames);
        int cycle = Math.Max(1, fieldWidth + 24);
        return ((afterType * 3) % cycle) - 12;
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
