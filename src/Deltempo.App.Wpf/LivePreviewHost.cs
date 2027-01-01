using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinTempCleaner.Models;
using WinTempCleaner.Services;

namespace WinTempCleaner;

/// <summary>
/// Developer-only live preview bridge (opt-in via <c>--live-preview [outDir]</c>).
///
/// The running app is elevated with a transparent DirectComposition window, so an
/// external harness cannot screenshot it (PrintWindow returns black) and UIPI blocks
/// a non-elevated driver. This host therefore renders frames from inside the process
/// with <see cref="RenderTargetBitmap"/> — the same offscreen path as
/// <c>--render-screens</c> — and stays alive so an agent can request a fresh frame
/// after every edit without a rebuild/relaunch cycle.
///
/// Protocol: loopback TCP (127.0.0.1, first free port from 47831). A named pipe was
/// tried first, but its default ACL denies the non-elevated client when the server
/// is elevated, and .NET has no PipeSecurity constructor to fix that. The first line
/// on each connection must be the per-launch token written to preview.ready (inside
/// the per-user temp directory, which is itself ACL'd to this user); the second line
/// is the command, and one reply line comes back. The command surface is limited to
/// view/size/theme/modal/show/hide/quit — no arbitrary actions.
///
/// Examples:
///   ping
///   view=Memory size=1100x720
///   view=Cleaner modal=settings theme=light
///   show | hide | quit
///
/// Each render writes preview.png (the offscreen frame) and preview.json (visual
/// tree with bounds/text/outside-window flags) into the output directory, so most
/// layout checks are numeric and need no image at all.
/// </summary>
internal static class LivePreviewHost
{
    private const int BasePort = 47831;
    private const int PortAttempts = 10;

    private static MainWindow _win = null!;
    private static string _outDir = null!;
    private static string _token = null!;
    private static int _port;
    private static TcpListener? _listener;

    // Preview state. Only touched on the UI thread (see HandleCommandAsync).
    private static MainWindow.WorkspaceView _view = MainWindow.WorkspaceView.Cleaner;
    private static MainWindow.WorkspaceView _appliedView = MainWindow.WorkspaceView.Cleaner;
    private static int _width = 1360;
    private static int _height = 840;
    private static bool _dark = true;
    private static bool _appliedDark = true;
    private static string _modal = "none";
    private static bool _shown;

    // Per-render tree counters, reset by RenderFrame.
    private static int _nodeCount;
    private static int _outsideCount;

    /// <summary>Creates the offscreen window, renders the first frame, starts the TCP loop.
    /// Called on the UI thread from <see cref="App.OnStartup"/>; returns immediately —
    /// the WPF dispatcher keeps the process alive until a <c>quit</c> command arrives.</summary>
    public static void Run(string outDir)
    {
        _outDir = outDir;
        Directory.CreateDirectory(_outDir);

        _win = new MainWindow();
        _win.MinWidth = 0;
        _win.MinHeight = 0;
        _win.Width = _width;
        _win.Height = _height;
        _win.WindowStartupLocation = WindowStartupLocation.Manual;
        _win.Left = -32000;
        _win.Top = -32000;
        _win.Show();

        SeedCleanerTargets(_win);
        string summary = RenderFrame();
        _token = Guid.NewGuid().ToString("N");
        _listener = StartListener();
        File.WriteAllText(
            Path.Combine(_outDir, "preview.ready"),
            $"pid={Environment.ProcessId} port={_port} token={_token} out={_outDir}{Environment.NewLine}{summary}{Environment.NewLine}");
        Console.WriteLine($"[Deltempo LivePreview] ready port={_port} out={_outDir} {summary}");

        _ = Task.Run(RunServerLoopAsync);
    }

    /// <summary>Same illustrative data as the --render-screens capture, so frames look real.</summary>
    private static void SeedCleanerTargets(MainWindow win)
    {
        var targets = CleanerService.GetDefaultTargets();
        long[] sizes = { 4200000000L, 2150000000L, 1850000000L, 3400000000L, 1500000000L, 950000000L, 750000000L };
        int i = 0;
        foreach (var t in targets)
        {
            t.SizeBytes = sizes[i % sizes.Length];
            t.FileCount = 140 + (i * 37);
            t.StatusMessage = "Scanned & Verified Safe";
            t.IsSelected = true;
            i++;
        }
        win.PopulateTargetsForScreenshots(targets);
    }

    private static TcpListener StartListener()
    {
        for (int port = BasePort; port < BasePort + PortAttempts; port++)
        {
            try
            {
                var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                _port = port;
                return listener;
            }
            catch (SocketException)
            {
                // Port busy (likely a stale preview host) — try the next one.
            }
        }
        throw new InvalidOperationException($"No free loopback port in {BasePort}..{BasePort + PortAttempts - 1} for the preview host.");
    }

    private static async Task RunServerLoopAsync()
    {
        TcpListener listener = _listener!;
        while (true)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or SocketException or InvalidOperationException)
            {
                return; // Listener stopped (quit) or fatally broken.
            }

            try
            {
                using (client)
                using (var reader = new StreamReader(client.GetStream(), leaveOpen: true))
                using (var writer = new StreamWriter(client.GetStream(), leaveOpen: true) { AutoFlush = true })
                {
                    string? token = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (!string.Equals(token, _token, StringComparison.Ordinal))
                    {
                        await writer.WriteLineAsync("err forbidden: bad preview token").ConfigureAwait(false);
                        continue;
                    }

                    string? line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (line is null) continue;

                    (string reply, bool quit) = await HandleCommandAsync(line).ConfigureAwait(false);
                    await writer.WriteLineAsync(reply).ConfigureAwait(false);
                    if (quit)
                    {
                        listener.Stop();
                        _listener = null;
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                // One bad connection must never kill the preview session.
                TraceLine($"connection error suppressed: {ex.Message}");
            }
        }
    }

    private static async Task<(string Reply, bool Quit)> HandleCommandAsync(string line)
    {
        try
        {
            var proposed = (_view, _width, _height, _dark, _modal, _shown);
            bool render = false;
            bool ping = false;
            bool quit = false;

            foreach (string token in line.Split(new[] { ' ', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = token.Trim();
                int eq = t.IndexOf('=');
                if (eq < 0)
                {
                    switch (t.ToLowerInvariant())
                    {
                        case "ping": ping = true; break;
                        case "render":
                        case "snapshot":
                        case "refresh": render = true; break;
                        case "show": proposed._shown = true; render = true; break;
                        case "hide": proposed._shown = false; render = true; break;
                        case "quit":
                        case "exit": quit = true; break;
                        default: return ($"err unknown command '{t}'", false);
                    }
                    continue;
                }

                string key = t[..eq].ToLowerInvariant();
                string value = t[(eq + 1)..];
                switch (key)
                {
                    case "view":
                        if (!TryParseView(value, out var view)) return ($"err unknown view '{value}'", false);
                        proposed._view = view; render = true; break;
                    case "size":
                        if (!TryParseSize(value, out int w, out int h)) return ($"err bad size '{value}' (want WxH)", false);
                        proposed._width = w; proposed._height = h; render = true; break;
                    case "theme":
                        if (value.Equals("dark", StringComparison.OrdinalIgnoreCase)) proposed._dark = true;
                        else if (value.Equals("light", StringComparison.OrdinalIgnoreCase)) proposed._dark = false;
                        else return ($"err unknown theme '{value}'", false);
                        render = true; break;
                    case "modal":
                        string m = value.ToLowerInvariant();
                        if (m is not ("none" or "settings" or "about" or "celebration"))
                            return ($"err unknown modal '{value}'", false);
                        proposed._modal = m; render = true; break;
                    case "show":
                        proposed._shown = ParseBool(value); render = true; break;
                    default:
                        return ($"err unknown key '{key}'", false);
                }
            }

            if (quit)
            {
                _ = Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    _win.Close();
                    Application.Current.Shutdown(0);
                });
                return ("ok bye", true);
            }

            if (ping && !render)
            {
                return ($"ok pid={Environment.ProcessId} view={_view} size={_width}x{_height} theme={(_dark ? "dark" : "light")} modal={_modal} shown={_shown}", false);
            }

            string summary = await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                (_view, _width, _height, _dark, _modal, _shown) = proposed;
                ApplyState();
                return RenderFrame();
            }).Task.ConfigureAwait(false);
            return (summary, false);
        }
        catch (Exception ex)
        {
            return ($"err {ex.GetType().Name}: {ex.Message}", false);
        }
    }

    private static void ApplyState()
    {
        _win.MinWidth = 0;
        _win.MinHeight = 0;
        _win.Width = _width;
        _win.Height = _height;

        if (_shown)
        {
            _win.Left = SystemParameters.VirtualScreenLeft + 80;
            _win.Top = SystemParameters.VirtualScreenTop + 80;
        }
        else
        {
            _win.Left = -32000;
            _win.Top = -32000;
        }

        if (_dark != _appliedDark)
        {
            _win.SetThemeForScreenshots(_dark);
            _appliedDark = _dark;
        }

        // SwitchWorkspaceView toggles back to Cleaner when handed the already-current
        // view, so only call it on an actual change.
        if (_appliedView != _view)
        {
            _win.SwitchWorkspaceView(_view);
            _appliedView = _view;
        }

        _win.HideAllModalsForScreenshots();
        if (_modal != "none")
        {
            _win.ShowModalForScreenshots(_modal);
        }
    }

    /// <summary>Renders preview.png + preview.json. Must run on the UI thread.</summary>
    private static string RenderFrame()
    {
        // Pump for a short wall-clock slice, not just to ApplicationIdle: workspace
        // overlays fade/slide in on storyboard time, and capturing at t=0 renders
        // their (fully laid out, tree-visible) content at opacity ~0 — a black frame
        // that looks like a layout bug but is only an animation not yet played.
        static void PumpForMilliseconds(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(milliseconds),
            };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        PumpForMilliseconds(600);
        _win.UpdateLayout();

        // Same offscreen-mask fix as --render-screens: under RenderTargetBitmap the
        // shell OpacityMask bindings have not resolved and would hide the whole UI.
        if (_win.FindName("InnerClippingShell") is System.Windows.Controls.Border shell && shell.OpacityMask is not null)
        {
            shell.OpacityMask = null;
        }
        if (_win.FindName("MasterShellBorder") is System.Windows.Controls.Border master)
        {
            master.OpacityMask = null;
        }

        int w = (int)Math.Round(_win.ActualWidth);
        int h = (int)Math.Round(_win.ActualHeight);
        if (w <= 0 || h <= 0) { w = _width; h = _height; }

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(_win);
        double contentRatio = MeasureContentRatio(rtb);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using (var ms = new MemoryStream())
        {
            encoder.Save(ms);
            WriteAtomic(Path.Combine(_outDir, "preview.png"), ms.ToArray());
        }

        _nodeCount = 0;
        _outsideCount = 0;
        var nodes = new List<Dictionary<string, object?>>();
        Walk(_win, nodes, w, h, depth: 0, clip: null);

        var payload = new Dictionary<string, object?>
        {
            ["view"] = _view.ToString(),
            ["size"] = $"{w}x{h}",
            ["width"] = w,
            ["height"] = h,
            ["requestedSize"] = $"{_width}x{_height}",
            ["theme"] = _dark ? "dark" : "light",
            ["modal"] = _modal,
            ["shown"] = _shown,
            ["contentRatio"] = Math.Round(contentRatio, 3),
            ["nodeCount"] = _nodeCount,
            ["outsideCount"] = _outsideCount,
            ["generatedAtUtc"] = DateTime.UtcNow.ToString("O"),
            ["png"] = "preview.png",
            ["nodes"] = nodes,
        };
        WriteAtomic(Path.Combine(_outDir, "preview.json"),
            System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload)));

        string summary = $"ok view={_view} size={w}x{h} theme={(_dark ? "dark" : "light")} modal={_modal} shown={_shown} "
            + $"png={Path.Combine(_outDir, "preview.png")} json={Path.Combine(_outDir, "preview.json")} "
            + $"nodes={_nodeCount} outside={_outsideCount} content={contentRatio:0.00}";
        TraceLine(summary);
        return summary;
    }

    private static void Walk(DependencyObject node, List<Dictionary<string, object?>> into, int winW, int winH, int depth, Rect? clip)
    {
        if (depth > 40 || _nodeCount >= 5000) return;

        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(node, i);
            if (child is not FrameworkElement fe)
            {
                Walk(child, into, winW, winH, depth + 1, clip);
                continue;
            }

            if (fe.Visibility == Visibility.Collapsed) continue;

            _nodeCount++;
            var entry = new Dictionary<string, object?> { ["type"] = fe.GetType().Name };
            if (!string.IsNullOrWhiteSpace(fe.Name)) entry["name"] = fe.Name;
            string automationId = AutomationProperties.GetAutomationId(fe);
            if (!string.IsNullOrWhiteSpace(automationId)) entry["automationId"] = automationId;

            string? text = ExtractText(fe);
            if (!string.IsNullOrEmpty(text)) entry["text"] = text.Length > 200 ? text[..200] : text;

            Rect? bounds = null;
            if (fe.ActualWidth > 0 && fe.ActualHeight > 0)
            {
                try
                {
                    bounds = fe.TransformToAncestor(_win)
                        .TransformBounds(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
                    Rect b = bounds.Value;
                    entry["x"] = (int)Math.Round(b.Left);
                    entry["y"] = (int)Math.Round(b.Top);
                    entry["w"] = (int)Math.Round(b.Width);
                    entry["h"] = (int)Math.Round(b.Height);

                    // "outside" means the VISIBLE part spills past the window.
                    // Scrollable/clipped content routinely extends past its viewport
                    // (and past the window) without ever painting there, so intersect
                    // with the accumulated ancestor clip first — otherwise a settings
                    // modal reports hundreds of false overflows for its scroll areas.
                    Rect visible = clip is null ? b : Intersect(b, clip.Value);
                    bool outside = !visible.IsEmpty
                        && (visible.Left < -2 || visible.Top < -2 || visible.Right > winW + 2 || visible.Bottom > winH + 2);
                    if (outside)
                    {
                        entry["outside"] = true;
                        _outsideCount++;
                    }
                }
                catch (InvalidOperationException)
                {
                    // Not connected to the window's visual tree (detached template part).
                }
            }

            Rect? childClip = clip;
            if (bounds.HasValue && (fe is ScrollViewer || fe.ClipToBounds))
            {
                childClip = clip is null ? bounds : Intersect(clip.Value, bounds.Value);
            }

            var children = new List<Dictionary<string, object?>>();
            Walk(fe, children, winW, winH, depth + 1, childClip);
            if (children.Count > 0) entry["children"] = children;
            into.Add(entry);
        }
    }

    private static Rect Intersect(Rect a, Rect b)
    {
        var r = a;
        r.Intersect(b);
        return r;
    }

    private static string? ExtractText(FrameworkElement fe)
    {
        string? text = fe switch
        {
            System.Windows.Controls.TextBlock tb => tb.Text,
            System.Windows.Controls.TextBox tbx => tbx.Text,
            System.Windows.Controls.ContentControl cc when cc.Content is string s => s,
            _ => null,
        };
        if (string.IsNullOrWhiteSpace(text))
        {
            text = AutomationProperties.GetName(fe);
        }
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    // Share of sampled pixels brighter than the dark shell canvas — same empty-frame
    // self-check as --render-screens, so a broken capture fails loudly instead of
    // looking like a real regression.
    private static double MeasureContentRatio(RenderTargetBitmap rtb)
    {
        int w = rtb.PixelWidth, h = rtb.PixelHeight;
        int stride = w * 4;
        var pixels = new byte[h * stride];
        rtb.CopyPixels(pixels, stride, 0);
        int lit = 0, total = 0;
        for (int y = 0; y < h; y += 3)
        {
            int row = y * stride;
            for (int x = 0; x < w; x += 3)
            {
                int i = row + x * 4;
                int sum = pixels[i] + pixels[i + 1] + pixels[i + 2];
                total++;
                if (sum > 220) lit++;
            }
        }
        return total == 0 ? 0 : (double)lit / total;
    }

    private static bool TryParseView(string value, out MainWindow.WorkspaceView view)
    {
        foreach (var candidate in Enum.GetValues<MainWindow.WorkspaceView>())
        {
            if (candidate.ToString().Equals(value, StringComparison.OrdinalIgnoreCase))
            {
                view = candidate;
                return true;
            }
        }
        (view, _) = value.ToLowerInvariant() switch
        {
            "repair" => (MainWindow.WorkspaceView.SystemRepair, true),
            "uninstall" or "apps" => (MainWindow.WorkspaceView.Apps, true),
            "large" or "largefiles" => (MainWindow.WorkspaceView.LargeFiles, true),
            _ => (default, false),
        };
        return value.ToLowerInvariant() is "repair" or "uninstall" or "apps" or "large" or "largefiles";
    }

    private static bool TryParseSize(string value, out int width, out int height)
    {
        width = height = 0;
        string[] parts = value.Split(new[] { 'x', 'X' });
        if (parts.Length != 2) return false;
        if (!int.TryParse(parts[0], out width) || !int.TryParse(parts[1], out height)) return false;
        return width is >= 200 and <= 10000 && height is >= 200 and <= 10000;
    }

    private static bool ParseBool(string value) =>
        value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1";

    private static void WriteAtomic(string path, byte[] bytes)
    {
        string tmp = path + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, overwrite: true);
    }

    private static void TraceLine(string message)
    {
        Console.WriteLine($"[Deltempo LivePreview] {message}");
        System.Diagnostics.Trace.WriteLine($"[Deltempo LivePreview] {message}");
    }
}
