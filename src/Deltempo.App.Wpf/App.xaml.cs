using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Core.Update;
using WinTempCleaner.Services;

namespace WinTempCleaner;

public partial class App : System.Windows.Application
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteConsoleInput(
        IntPtr hConsoleInput,
        [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] INPUT_RECORD[] lpBuffer,
        uint nLength,
        out uint lpNumberOfEventsWritten);

    [DllImport("shell32.dll", SetLastError = true)]
    private static extern void SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string AppID);

    [StructLayout(LayoutKind.Sequential)]
    private struct KEY_EVENT_RECORD
    {
        public bool bKeyDown;
        public ushort wRepeatCount;
        public ushort wVirtualKeyCode;
        public ushort wVirtualScanCode;
        public char UnicodeChar;
        public uint dwControlKeyState;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUT_RECORD_UNION
    {
        [FieldOffset(0)]
        public KEY_EVENT_RECORD KeyEvent;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT_RECORD
    {
        public ushort EventType;
        public INPUT_RECORD_UNION Event;
    }

    private const int ATTACH_PARENT_PROCESS = -1;
    private const int STD_INPUT_HANDLE = -10;
    private const int STD_OUTPUT_HANDLE = -11;
    private const int STD_ERROR_HANDLE = -12;
    private const ushort KEY_EVENT = 0x0001;
    private const ushort VK_RETURN = 0x000D;

    protected override void OnStartup(StartupEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        var args = e.Args;

        // ═══════════════════════════════════════════════════════════════════
        // MODE 1: EMBEDDED UPDATER MODE — --update <transactionId>
        // Minimal mode: runs update transaction, returns exit code, no GUI.
        // Must be checked BEFORE any WPF initialization.
        // ═══════════════════════════════════════════════════════════════════
        if (args.Length >= 2 && args[0] == "--update")
        {
            int exitCode = RunEmbeddedUpdater(args[1]);
            Shutdown(exitCode);
            return;
        }

        // ═══════════════════════════════════════════════════════════════════
        // MODE 2: NORMAL STARTUP — recover incomplete transactions first
        // ═══════════════════════════════════════════════════════════════════
        try
        {
            SetCurrentProcessExplicitAppUserModelID("Deltempo.Guardian.WindowsCleaner");
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] SetAppUserModelID suppressed: {ex.Message}");
        }

        base.OnStartup(e);

        InitializeDiagnostics();

        if (args.Length >= 1 && args[0] == "--render-screens")
        {
            string targetDir = args.Length >= 2 ? args[1] : Path.Combine(AppContext.BaseDirectory, "app_screens");
            // Optional explicit capture size so the harness can sweep small windows:
            //   Deltempo.exe --render-screens <outDir> <width> <height>
            int capW = args.Length >= 3 && int.TryParse(args[2], out int wArg) ? wArg : 1360;
            int capH = args.Length >= 4 && int.TryParse(args[3], out int hArg) ? hArg : 840;
            RenderScreenshots(targetDir, capW, capH);
            Shutdown(0);
            return;
        }

        // MODE 2b: LIVE PREVIEW — persistent offscreen window driven over the
        // deltempo-live-preview named pipe (see LivePreviewHost). Developer tool:
        // renders preview.png + preview.json on each command, no desktop capture.
        // Must stay ahead of MODE 4 (CLI) and MODE 5 (single-instance GUI), and must
        // NOT call Shutdown — the pipe host runs until it receives 'quit'.
        if (args.Length >= 1 && args[0] == "--live-preview")
        {
            string previewDir = args.Length >= 2 ? args[1] : Path.Combine(Path.GetTempPath(), "deltempo-preview");
            LivePreviewHost.Run(previewDir);
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                DiagnosticIncidentService.Capture(ex, "gui-appdomain", DiagnosticSeverity.Fatal);
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            DiagnosticIncidentService.Capture(e.Exception, "gui-task", DiagnosticSeverity.Background);
            e.SetObserved();
        };

        DispatcherUnhandledException += (s, args) =>
        {
            DiagnosticIncident incident;
            try
            {
                incident = DiagnosticIncidentService.Capture(
                    args.Exception, "gui-dispatcher", DiagnosticSeverity.Fatal);
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[Deltempo] Incident capture suppressed: {ex.Message}");
                return;
            }

            // Fatal path: the dispatcher event has no Handled flag set by
            // default, so WPF terminates after this handler. Show the
            // professional crash dialog first when a window exists;
            // the dialog itself never throws back into crash handling.
            try
            {
                if (MainWindow != null)
                {
                    var dialog = new WinTempCleaner.Views.CrashReportWindow(incident)
                    {
                        Owner = MainWindow,
                    };
                    dialog.ShowDialog();
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[Deltempo] Crash dialog suppressed: {ex.Message}");
            }
        };

        // Crash/power-loss recovery: attempt recovery of incomplete update transactions
        // BEFORE any GUI initialization. Skip the active handshake transaction if present.
        string? handshakeTxId = (args.Length >= 2 && args[0] == "--update-handshake") ? args[1] : null;
        try
        {
            UpdateRecoveryHelper.RecoverIncompleteTransactionsAsync(msg => Trace.WriteLine(msg), handshakeTxId)
                .GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] Update recovery suppressed: {ex.Message}");
        }

        // Shell integration is prepared in the background, and only for GUI launches.
        // CLI invocations must never mutate the host, and the console binary is what actually
        // backs the `deltempo` command (see CliProvisioningService), so this cannot run inline.
        bool isCliInvocation = args.Length > 0 && args[0] != "--update-handshake";

        // ═══════════════════════════════════════════════════════════════════
        // MODE 3: HEALTH HANDSHAKE — signal health after update
        // ═══════════════════════════════════════════════════════════════════
        if (handshakeTxId != null)
        {
            HandleUpdateHandshake(handshakeTxId);
        }

        // Transaction-aware cleanup (preserves active update journals)
        UpdateService.CleanupPendingUpdateArtifacts();

        // ═══════════════════════════════════════════════════════════════════
        // MODE 4: CLI — any other arguments go to CLI runner
        // ═══════════════════════════════════════════════════════════════════
        if (isCliInvocation)
        {
            bool isAttached = SetupConsoleStream();
            int exitCode = CliRunner.RunAsync(args).GetAwaiter().GetResult();
            try { Console.Out.Flush(); } catch { }
            if (isAttached)
            {
                ReleaseConsoleAndSignalPrompt();
            }
            Environment.Exit(exitCode);
            return;
        }

        // ═══════════════════════════════════════════════════════════════════
        // MODE 5: GUI — normal WPF application
        // ═══════════════════════════════════════════════════════════════════
        if (!SingleInstanceManager.TryAcquire())
        {
            SingleInstanceManager.NotifyExistingInstance();
            Shutdown(0);
            return;
        }

        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();

        // Makes `deltempo` usable in a terminal after this single launch. Runs detached so a slow
        // or offline network can never delay or block the dashboard.
        _ = Task.Run(() => ProvisionCliIntegrationAsync());
    }

    /// <summary>
    /// Provisions the console CLI binary and installs the shell integration that exposes the
    /// <c>deltempo</c> command, then tells the user once that a new terminal is required.
    /// </summary>
    private static async Task ProvisionCliIntegrationAsync()
    {
        try
        {
            bool wasRegistered = CliRegistrationService.GetRegistrationStatus().IsFullyRegistered;
            if (!await CliRegistrationService.EnsureCliRegisteredAsync())
            {
                Trace.WriteLine("[Deltempo] CLI integration unavailable; `deltempo` was not installed.");
                return;
            }

            // First successful install only, so the notice appears once rather than on every launch.
            if (!wasRegistered)
            {
                await Application.Current.Dispatcher.InvokeAsync(() =>
                    TrayService.ShowNotification(
                        "Deltempo CLI is ready",
                        "Type 'deltempo' in a NEW terminal window to use the command line."));
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] CLI integration suppressed: {ex.Message}");
        }
    }

    /// <summary>
    /// Embedded updater mode. Runs the update transaction without starting the WPF UI.
    /// This allows Deltempo to update itself while shipping as a single executable.
    /// </summary>
    private static int RunEmbeddedUpdater(string transactionId)
    {
        string logDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Deltempo", "Updates", transactionId);
        Directory.CreateDirectory(logDir);
        string logFile = Path.Combine(logDir, "updater.log");

        void Log(string msg)
        {
            string line = $"[{DateTime.UtcNow:O}] {msg}";
            Console.WriteLine(line);
            Trace.WriteLine(line);
            try
            {
                if (!PathSecurity.HasReparsePointComponent(logFile))
                {
                    File.AppendAllText(logFile, line + Environment.NewLine);
                }
            }
            catch { }
        }

        Log("Deltempo Embedded Updater starting...");

        var journal = TransactionJournal.Load(transactionId);
        if (journal == null)
        {
            Log($"Error: Transaction journal not found for '{transactionId}'.");
            return 1;
        }

        Log($"Executing transaction {transactionId} (state: {journal.State}, target: {journal.TargetPath})");

        var coordinator = new UpdateTransactionCoordinator(journal, Log);
        bool success = coordinator.ExecuteAsync().GetAwaiter().GetResult();

        Log(success ? "Transaction completed successfully." : $"Transaction failed: {journal.ErrorMessage}");
        return success ? 0 : 1;
    }

    private static bool SetupConsoleStream()
    {
        try
        {
            // If already redirected (e.g. piped via '| Out-Host' or file redirection), don't attach console
            if (Console.IsOutputRedirected)
            {
                Console.OutputEncoding = Encoding.UTF8;
                return false;
            }

            bool attached = AttachConsole(ATTACH_PARENT_PROCESS);
            if (attached)
            {
                IntPtr stdOutHandle = GetStdHandle(STD_OUTPUT_HANDLE);
                if (stdOutHandle != IntPtr.Zero && stdOutHandle != new IntPtr(-1))
                {
                    var safeHandle = new Microsoft.Win32.SafeHandles.SafeFileHandle(stdOutHandle, ownsHandle: false);
                    var fs = new FileStream(safeHandle, FileAccess.Write);
                    var writer = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
                    Console.SetOut(writer);
                    Console.SetError(writer);
                    Console.OutputEncoding = Encoding.UTF8;
                }
                return true;
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
        }
        return false;
    }

    /// <summary>
    /// When attached to an interactive parent console, synthesizes an Enter keystroke
    /// into the console input buffer so that cmd.exe / PowerShell prints a fresh prompt
    /// on a brand-new line instead of leaving the cursor stranded on the output text.
    /// </summary>
    private static void ReleaseConsoleAndSignalPrompt()
    {
        try
        {
            Console.Out.Flush();
            Console.Error.Flush();

            IntPtr stdIn = GetStdHandle(STD_INPUT_HANDLE);
            if (stdIn != IntPtr.Zero && stdIn != new IntPtr(-1))
            {
                var records = new INPUT_RECORD[2];

                // Key Down: Enter
                records[0] = new INPUT_RECORD
                {
                    EventType = KEY_EVENT,
                    Event = new INPUT_RECORD_UNION
                    {
                        KeyEvent = new KEY_EVENT_RECORD
                        {
                            bKeyDown = true,
                            wRepeatCount = 1,
                            wVirtualKeyCode = VK_RETURN,
                            wVirtualScanCode = 0x1C,
                            UnicodeChar = '\r',
                            dwControlKeyState = 0
                        }
                    }
                };

                // Key Up: Enter
                records[1] = new INPUT_RECORD
                {
                    EventType = KEY_EVENT,
                    Event = new INPUT_RECORD_UNION
                    {
                        KeyEvent = new KEY_EVENT_RECORD
                        {
                            bKeyDown = false,
                            wRepeatCount = 1,
                            wVirtualKeyCode = VK_RETURN,
                            wVirtualScanCode = 0x1C,
                            UnicodeChar = '\r',
                            dwControlKeyState = 0
                        }
                    }
                };

                WriteConsoleInput(stdIn, records, (uint)records.Length, out _);
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] ReleaseConsoleAndSignalPrompt exception: {ex.Message}");
        }
        finally
        {
            try { FreeConsole(); } catch { }
        }
    }

    /// <summary>
    /// Handles the --update-handshake argument from the embedded updater.
    /// Signals health to the updater via EventWaitHandle and health.signal file.
    /// </summary>
    private void HandleUpdateHandshake(string txId)
    {
        try
        {
            string updatesDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Deltempo", "Updates", txId);

            string healthSignalPath = Path.Combine(updatesDir, "health.signal");

            // Echo the per-transaction nonce from the journal so the updater
            // can distinguish this signal from a planted health.signal file.
            string? healthNonce = null;
            try { healthNonce = TransactionJournal.Load(txId)?.HealthNonce; } catch { }
            string signalText = !string.IsNullOrWhiteSpace(healthNonce)
                ? $"OK:{healthNonce}:{DateTime.UtcNow:O}"
                : $"OK:{DateTime.UtcNow:O}";

            // Wait for essential initialization (MainWindow loaded, tray icon ready)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                try
                {
                    // Write health signal file
                    File.WriteAllText(healthSignalPath, signalText);

                    // Signal the EventWaitHandle (nonce-bound name; see TransactionJournal)
                    string eventName = TransactionJournal.HealthEventName(txId, healthNonce);
                    using var evt = System.Threading.EventWaitHandle.OpenExisting(eventName);
                    evt.Set();

                    Trace.WriteLine($"[Deltempo] Update health handshake signaled for transaction {txId}.");
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"[Deltempo] Health handshake signal failed: {ex.Message}");
                }
            }));
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] Update handshake setup failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Attaches a size-rolled local file trace listener so the diagnostic traces
    /// emitted across the core are visible in released builds (previously Debug-only).
    /// Local file only — no network activity, preserving the zero-telemetry promise.
    /// </summary>
    private static void InitializeDiagnostics()
    {
        try
        {
            string logDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Deltempo", "logs");

            var listener = RollingFileTraceListener.TryCreate(Path.Combine(logDir, "deltempo.log"));
            if (listener != null)
            {
                Trace.Listeners.Add(listener);
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] Diagnostics initialization suppressed: {ex.Message}");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            TrayService.Dispose();
            SingleInstanceManager.Release();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] Suppressed exception: {ex.Message}");
        }

        base.OnExit(e);
    }

    /// <summary>
    /// Offscreen UI capture used by the visual-regression harness.
    /// Renders each workspace through a RenderTargetBitmap, so it does not depend on a
    /// visible desktop and is not affected by UIPI when the app is running elevated.
    /// The size is parameterised so small-window layout regressions are detectable; it
    /// previously only ever produced 1360x840 frames.
    /// </summary>
    private static void RenderScreenshots(string outDir, int width = 1360, int height = 840)
    {
        try
        {
            Directory.CreateDirectory(outDir);
            var win = new MainWindow();
            // Clear the XAML minimums at runtime so one build can render every size, and
            // so a capture is never silently clamped back up to the XAML floor.
            win.MinWidth = 0;
            win.MinHeight = 0;
            win.Width = width;
            win.Height = height;
            // Lay the window out without flashing it over the user's desktop.
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.Left = -32000;
            win.Top = -32000;
            win.Show();

            void PumpEvents()
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                win.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
            }

            void CaptureView(string filename)
            {
                PumpEvents();
                win.UpdateLayout();

                // The shell clips its corners with an OpacityMask whose VisualBrush is sized
                // by binding to the shell's own ActualWidth/ActualHeight. Under offscreen
                // rendering those bindings have not resolved, so the mask collapses and hides
                // the entire UI. Render the shell's own child instead, which is the real
                // content, and apply the rounded corner at the bitmap level afterwards.
                if (win.FindName("InnerClippingShell") is System.Windows.Controls.Border shell && shell.OpacityMask is not null)
                {
                    shell.OpacityMask = null;
                }
                if (win.FindName("MasterShellBorder") is System.Windows.Controls.Border master)
                {
                    master.OpacityMask = null;
                }

                // Measure the real laid-out visual rather than trusting the requested size,
                // so a clamped/overridden window still yields a correct frame.
                int w = (int)Math.Round(win.ActualWidth);
                int h = (int)Math.Round(win.ActualHeight);
                if (w <= 0 || h <= 0) { w = width; h = height; }

                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                rtb.Render(win);

                // Self-check: if the shell mask ever fails to resolve again the frame comes
                // out as a near-empty ambient background, which is indistinguishable from a
                // real regression unless we measure it. Report the content ratio so a broken
                // capture fails loudly instead of being published as evidence.
                double contentRatio = MeasureContentRatio(rtb);

                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                using var fs = File.Create(Path.Combine(outDir, filename));
                encoder.Save(fs);

                string warn = contentRatio < 0.05 ? " <-- SUSPECT: frame looks empty" : "";
                Console.WriteLine($"[Deltempo ScreenCapture] {filename} {w}x{h} content={contentRatio:P1}{warn}");
            }

            // Share of sampled pixels that are clearly brighter than the dark shell canvas.
            static double MeasureContentRatio(System.Windows.Media.Imaging.RenderTargetBitmap rtb)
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

            // 1. Cleaner view
            win.SwitchWorkspaceView(WinTempCleaner.MainWindow.WorkspaceView.Cleaner);
            var targets = WinTempCleaner.Services.CleanerService.GetDefaultTargets();
            long[] sizes = { 4200000000L, 2150000000L, 1850000000L, 3400000000L, 1500000000L, 950000000L, 750000000L };
            int sidx = 0;
            foreach (var t in targets)
            {
                t.SizeBytes = sizes[sidx % sizes.Length];
                t.FileCount = 140 + (sidx * 37);
                t.StatusMessage = "Scanned & Verified Safe";
                t.IsSelected = true;
                sidx++;
            }
            win.PopulateTargetsForScreenshots(targets);
            CaptureView("app_cleaner.png");

            // 2. Memory Optimizer
            win.SwitchWorkspaceView(WinTempCleaner.MainWindow.WorkspaceView.Memory);
            CaptureView("app_memory.png");

            // 3. Startup Manager
            win.SwitchWorkspaceView(WinTempCleaner.MainWindow.WorkspaceView.Startup);
            CaptureView("app_startup.png");

            // 4. System Repair
            win.SwitchWorkspaceView(WinTempCleaner.MainWindow.WorkspaceView.SystemRepair);
            CaptureView("app_repair.png");

            // 5. App Uninstaller
            win.SwitchWorkspaceView(WinTempCleaner.MainWindow.WorkspaceView.Apps);
            CaptureView("app_uninstaller.png");

            // 6. Modals - the surfaces most at risk in a short window. These previously
            // carried fixed MaxHeight values larger than the window floor, which pushed
            // their footer actions out of reach.
            win.SwitchWorkspaceView(WinTempCleaner.MainWindow.WorkspaceView.Cleaner);
            win.ShowModalForScreenshots("settings");
            CaptureView("modal_settings.png");
            win.HideAllModalsForScreenshots();

            win.ShowModalForScreenshots("about");
            CaptureView("modal_about.png");
            win.HideAllModalsForScreenshots();

            win.ShowModalForScreenshots("celebration");
            CaptureView("modal_celebration.png");
            win.HideAllModalsForScreenshots();

            // 7. Light theme - the semantic colour tokens must be legible on white too.
            win.SetThemeForScreenshots(dark: false);
            CaptureView("theme_light_cleaner.png");
            win.ShowModalForScreenshots("settings");
            CaptureView("theme_light_settings.png");
            win.HideAllModalsForScreenshots();
            win.SetThemeForScreenshots(dark: true);

            win.Close();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Deltempo ScreenCapture] Error: {ex.Message}");
        }
    }
}
