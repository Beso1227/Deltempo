using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using WinTempCleaner.Models;
using WinTempCleaner.Services;

namespace WinTempCleaner.Views.Modals;

/// <summary>
/// On-demand security scan for crypto miners and malware persistence.
/// Findings carry their evidence; removal is per-item confirmed and permanent
/// (stated explicitly in the preview), reusing the pinned-termination and
/// validated-delete machinery from Core.
/// </summary>
public partial class SecurityScanModal : UserControl
{
    private readonly ObservableCollection<SecurityRow> _rows = new();

    public event Action<string, LogLevel>? LogRequested;
    public event Action? Closed;

    public SecurityScanModal()
    {
        InitializeComponent();
        SecurityFindingsItemsControl.ItemsSource = _rows;
    }

    public void Open()
    {
        Visibility = Visibility.Visible;
        SoundService.PlayClickSound();
    }

    public void CloseModal()
    {
        Visibility = Visibility.Collapsed;
        SoundService.PlayClickSound();
        Closed?.Invoke();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => CloseModal();

    private sealed class SecurityRow
    {
        public required SecurityFinding Finding { get; init; }
        public bool IsChecked { get; set; }
        public bool IsRemovable => Finding.Bucket != SecurityBucket.KnownMiner;
        public string Title => Finding.Title;
        public string BucketLabel => Finding.Bucket switch
        {
            SecurityBucket.Confirmed => "Confirmed threat",
            SecurityBucket.Suspicious => "Suspicious",
            _ => "Known miner (signed)",
        };
        public string PathLabel => string.Join("\n", Finding.BinaryPaths);
        public string EvidenceLabel => string.Join("\n", Finding.Evidence);
    }

    private async void RunScan_Click(object sender, RoutedEventArgs e)
    {
        SecurityRunBtn.IsEnabled = false;
        SecurityRemoveBtn.IsEnabled = false;
        SecurityStatusText.Text = "Scanning processes, persistence and pool connections…";
        try
        {
            var findings = await Task.Run(() => SecurityScanService.ScanAsync(
                (msg, lvl) => Dispatcher.Invoke(() => LogRequested?.Invoke(msg, lvl)),
                CancellationToken.None));

            _rows.Clear();
            foreach (var f in findings)
            {
                _rows.Add(new SecurityRow
                {
                    Finding = f,
                    IsChecked = f.Bucket == SecurityBucket.Confirmed,
                });
            }

            int confirmed = findings.Count(f => f.Bucket == SecurityBucket.Confirmed);
            int suspicious = findings.Count(f => f.Bucket == SecurityBucket.Suspicious);
            int known = findings.Count(f => f.Bucket == SecurityBucket.KnownMiner);
            SecuritySummaryText.Text = findings.Count == 0
                ? "Scan complete — no miner or persistence threats detected."
                : $"Scan complete: {confirmed} confirmed, {suspicious} suspicious, {known} known signed miner(s).";
            SecurityStatusText.Text = findings.Count == 0
                ? "Nothing to remove."
                : "Review the evidence per item, then Remove Selected. Known signed miners are never pre-selected.";
            SecurityRemoveBtn.IsEnabled = _rows.Any(r => r.IsChecked && r.IsRemovable);
            LogRequested?.Invoke(
                $"[Security] Scan finished: {confirmed} confirmed, {suspicious} suspicious, {known} known miner(s).",
                confirmed > 0 ? LogLevel.Warning : LogLevel.Info);
        }
        catch (Exception ex)
        {
            SecurityStatusText.Text = $"Scan failed: {ex.Message}";
            LogRequested?.Invoke($"[Security] Scan failed: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            SecurityRunBtn.IsEnabled = true;
        }
    }

    private async void RemoveSelected_Click(object sender, RoutedEventArgs e)
    {
        var selected = _rows.Where(r => r.IsChecked && r.IsRemovable).Select(r => r.Finding).ToList();
        if (selected.Count == 0)
        {
            SecurityStatusText.Text = "No removable items selected.";
            return;
        }

        var preview = new StringBuilder();
        preview.AppendLine($"PERMANENTLY remove {selected.Count} item(s)?");
        preview.AppendLine("Processes will be terminated, their persistence (services/tasks/Run keys/WMI) removed, and payload files deleted permanently. This cannot be undone.");
        preview.AppendLine();
        foreach (var f in selected)
        {
            preview.AppendLine($"• [{f.Bucket}] {f.Title}");
            foreach (string path in f.BinaryPaths) preview.AppendLine($"    {path}");
        }

        var answer = AppDialog.Show(preview.ToString(), "Remove Selected Threats",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        SecurityRemoveBtn.IsEnabled = false;
        SecurityRunBtn.IsEnabled = false;
        try
        {
            var removedRows = new List<SecurityRow>();
            foreach (var finding in selected)
            {
                var lines = await Task.Run(() => MalwareRemovalService.RemoveFinding(finding,
                    (msg, lvl) => Dispatcher.Invoke(() => LogRequested?.Invoke(msg, lvl))));
                foreach (string line in lines)
                {
                    SecurityStatusText.Text = line;
                    LogRequested?.Invoke($"[Security] {line}", LogLevel.Warning);
                }

                bool fullyGone = finding.BinaryPaths.All(p => !File.Exists(p) && !Directory.Exists(p));
                if (fullyGone)
                {
                    var row = _rows.FirstOrDefault(r => ReferenceEquals(r.Finding, finding));
                    if (row != null) removedRows.Add(row);
                }
            }

            foreach (var row in removedRows) _rows.Remove(row);
            SecuritySummaryText.Text = $"{removedRows.Count} item(s) removed. {_rows.Count} finding(s) remain.";
            SecurityStatusText.Text = "Removal finished. Re-run the scan to verify the device is clean.";
        }
        catch (Exception ex)
        {
            SecurityStatusText.Text = $"Removal failed: {ex.Message}";
            LogRequested?.Invoke($"[Security] Removal failed: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            SecurityRunBtn.IsEnabled = true;
            SecurityRemoveBtn.IsEnabled = _rows.Any(r => r.IsChecked && r.IsRemovable);
        }
    }
}
