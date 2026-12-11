using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using WinTempCleaner.Core.Diagnostics;

namespace WinTempCleaner.Views;

/// <summary>
/// Professional crash dialog: friendly headline, redacted technical
/// details, and explicit user-controlled actions only — copy
/// diagnostics, copy the log file, open the folder, or jump to the
/// prefilled GitHub issue form. Nothing uploads automatically;
/// the Report button only opens the browser with prefilled text
/// the user reviews before submitting.
/// </summary>
public partial class CrashReportWindow : Window
{
    private readonly DiagnosticIncident _incident;

    public CrashReportWindow(DiagnosticIncident incident)
    {
        ArgumentNullException.ThrowIfNull(incident);
        _incident = incident;
        InitializeComponent();

        bool fatal = incident.Severity == DiagnosticSeverity.Fatal;
        CrashSubtitleText.Text = fatal
            ? "Deltempo has to close to avoid leaving anything half-done. Your files were not changed by the failing operation unless it says otherwise below."
            : "This operation failed, but Deltempo is still running and your files are safe.";
        CrashIncidentText.Text = $"{incident.IncidentId}  ·  {incident.ErrorCode}  ·  {incident.Source}";
        CrashMessageText.Text = incident.Message;
        CrashDetailsTextBox.Text = CrashReportUrlBuilder.BuildClipboardText(incident);

        CrashCopyDiagnosticsBtn.Content = "Copy diagnostics";
        CrashCopyLogBtn.Content = "Copy log file";
        CrashReportBtn.Content = "Report on GitHub ↗";
        CrashOpenFolderBtn.Content = "Open diagnostics folder";
        CrashRestartBtn.Content = fatal ? "Restart Deltempo" : "Continue";
        CrashCloseBtn.Content = "Close";
        CrashRestartHintText.Text = fatal
            ? "Restart launches a fresh Deltempo instance."
            : string.Empty;
    }

    private void CrashCopyDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(CrashReportUrlBuilder.BuildClipboardText(_incident));
            CrashStatusText.Text = "Diagnostics copied — paste them into a GitHub issue or an email.";
        }
        catch (Exception ex)
        {
            CrashStatusText.Text = $"Copy failed: {ex.Message}";
        }
    }

    private void CrashCopyLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? logFile = ResolveLogFile();
            if (string.IsNullOrEmpty(logFile) || !File.Exists(logFile))
            {
                CrashStatusText.Text = "No log file was captured for this incident. Use Copy diagnostics instead.";
                return;
            }

            var files = new System.Collections.Specialized.StringCollection { logFile };
            Clipboard.SetFileDropList(files);
            CrashStatusText.Text = $"Log file copied: {Path.GetFileName(logFile)} — paste it into Explorer, email, or GitHub.";
        }
        catch (Exception ex)
        {
            CrashStatusText.Text = $"Copy failed: {ex.Message}";
        }
    }

    private void CrashReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string url = CrashReportUrlBuilder.BuildIssueUrl(_incident);
            bool truncated = url.Length >= CrashReportUrlBuilder.MaxUrlLength;
            if (truncated)
            {
                Clipboard.SetText(CrashReportUrlBuilder.BuildClipboardText(_incident));
                CrashStatusText.Text = "Report is long, so the full diagnostics were copied — paste them into the form and attach the log/ZIP file.";
            }

            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            CrashStatusText.Text = $"Could not open the browser: {ex.Message}";
        }
    }

    private void CrashOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? dir = _incident.BundleDirectory;
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{dir}\"") { UseShellExecute = true });
                CrashStatusText.Text = $"Opened: {dir}";
            }
            else
            {
                CrashStatusText.Text = "No diagnostics folder was captured for this incident.";
            }
        }
        catch (Exception ex)
        {
            CrashStatusText.Text = $"Could not open the folder: {ex.Message}";
        }
    }

    private void CrashRestart_Click(object sender, RoutedEventArgs e)
    {
        if (_incident.Severity != DiagnosticSeverity.Fatal)
        {
            Close();
            return;
        }

        try
        {
            string exe = Environment.ProcessPath ?? string.Empty;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[Deltempo] Crash restart suppressed: {ex.Message}");
        }

        Application.Current.Shutdown();
    }

    private void CrashClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private string? ResolveLogFile()
    {
        if (!string.IsNullOrEmpty(_incident.BundleDirectory))
        {
            string candidate = Path.Combine(_incident.BundleDirectory, "app.log");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        string rolling = DiagnosticIncidentService.GetDefaultTraceLogPath();
        return File.Exists(rolling) ? rolling : null;
    }
}
