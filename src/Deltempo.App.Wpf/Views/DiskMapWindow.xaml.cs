using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinTempCleaner.Core.Discovery;
using WinTempCleaner.Models;
using WinTempCleaner.Services;

namespace WinTempCleaner.Views;

/// <summary>
/// Hierarchical disk map for one folder: every file sized by its bytes,
/// folders drillable, with the scan saved to history so the next scan
/// of the same folder reports what actually changed. Deleting here
/// means exactly one thing — the existing safety-revalidated
/// Recycle Bin move, after confirmation.
/// </summary>
public partial class DiskMapWindow : Window
{
    private readonly List<DiskFolderNode> _nav = new();
    private FolderScanSnapshot? _snapshot;
    private List<FolderScanEntry>? _filteredEntries;
    private DiskFolderNode? _selected;
    private bool _busy;
    private FolderLiveWatcher? _watcher;
    private string _viewMode = "TREEMAP";
    private bool _showTrends;
    private readonly System.Windows.Threading.DispatcherTimer _liveTimer;
    private DateTime _liveScanUtc;

    public DiskMapWindow()
    {
        InitializeComponent();
        Title = LocalizationService.Get("DiskMap");
        DiskMapTitleText.Text = LocalizationService.Get("DiskMap");
        DiskMapSubtitleText.Text = LocalizationService.Get("DiskMapSubtitle");
        DiskMapBrowseBtn.Content = LocalizationService.Get("DiskMapBrowse");
        DiskMapScanBtn.Content = LocalizationService.Get("DiskMapScan");
        DiskMapCredentialsBtn.Content = LocalizationService.Get("DiskMapCredentials");
        DiskMapMoveCredentialBtn.Content = LocalizationService.Get("DiskMapMoveCredential");
        DiskMapVolumeBtn.Content = LocalizationService.Get("DiskMapVolume");
        DiskMapUndoVaultCheckBox.Content = LocalizationService.Get("DiskMapUndoVault");
        DiskMapUndoVaultCheckBox.IsChecked = SettingsService.Current.UndoVaultEnabled;
        DiskMapExportBtn.Content = LocalizationService.Get("DiskMapExport");
        DiskMapTrendsBtn.Content = LocalizationService.Get("DiskMapTrends");
        DiskMapNearDupBtn.Content = LocalizationService.Get("DiskMapNearDup");
        DiskMapViewTreemapBtn.Content = LocalizationService.Get("DiskMapViewTreemap");
        DiskMapViewSunburstBtn.Content = LocalizationService.Get("DiskMapViewSunburst");
        DiskMapViewCirclesBtn.Content = LocalizationService.Get("DiskMapViewCircles");
        DiskMapViewCityBtn.Content = LocalizationService.Get("DiskMapViewCity");
        DiskMapSteamBtn.Content = LocalizationService.Get("DiskMapSteam");
        DiskMapAskBtn.Content = LocalizationService.Get("DiskMapQueryAsk");
        DiskMapFilterBtn.Content = LocalizationService.Get("DiskMapQueryFilter");
        DiskMapQueryTextBox.ToolTip = LocalizationService.Get("DiskMapQueryPlaceholder");
        DiskMapBudgetBtn.Content = LocalizationService.Get("DiskMapBudget");
        DiskMapTurboCheckBox.Content = LocalizationService.Get("DiskMapTurbo");
        DiskMapTurboCheckBox.IsChecked = SettingsService.Current.UseMftTurboScan;
        DiskMapLiveCheckBox.Content = LocalizationService.Get("DiskMapLive");
        _liveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _liveTimer.Tick += LiveTimer_Tick;
        Closed += (_, _) => StopLiveWatch();
        DiskMapOffloadFilteredBtn.Content = LocalizationService.Get("DiskMapOffloadFiltered");
        DiskMapOffloadBtn.Content = LocalizationService.Get("DiskMapOffload");
        DiskMapRecycleBtn.Content = LocalizationService.Get("DiskMapRecycleFile");
        DiskMapCloseBtn.Content = LocalizationService.Get("DiskMapClose");
        DiskMapEmptyText.Text = LocalizationService.Get("DiskMapNoScan");
        DiskMapRecycleBtn.IsEnabled = false;
        DiskMapOffloadBtn.IsEnabled = false;
        DiskMapMoveCredentialBtn.IsEnabled = false;
    }

    private void DiskMapLive_Toggled(object sender, RoutedEventArgs e)
    {
        if (DiskMapLiveCheckBox.IsChecked == true)
        {
            if (_snapshot == null)
            {
                DiskMapLiveCheckBox.IsChecked = false;
                return;
            }

            _watcher = new FolderLiveWatcher(_snapshot.RootPath);
            _watcher.Start();
            _liveScanUtc = DateTime.UtcNow;
            _liveTimer.Start();
        }
        else
        {
            StopLiveWatch();
        }
    }

    private void StopLiveWatch()
    {
        _liveTimer.Stop();
        _watcher?.Dispose();
        _watcher = null;
    }

    private async void LiveTimer_Tick(object? sender, EventArgs e)
    {
        if (_watcher == null || _snapshot == null || _busy)
        {
            return;
        }

        var top = _watcher.GetTopWriters(TimeSpan.FromMinutes(1), maxResults: 3);
        if (top.Count > 0)
        {
            DiskMapStatusText.Text = string.Join(" · ", top.Select(w =>
                $"{w.RelativePath} ({TargetFolderInfo.FormatBytes(w.BytesWritten)})"));
        }

        var last = _watcher.LastActivityUtc;
        if (last.HasValue &&
            last.Value < DateTime.UtcNow.AddSeconds(-3) &&
            _watcher.HasActivitySince(_liveScanUtc))
        {
            _liveScanUtc = DateTime.UtcNow;
            _busy = true;
            try
            {
                _snapshot = await ScanWithSettingsAsync(_snapshot.RootPath);
                _filteredEntries = null;
                DiskMapOffloadFilteredBtn.Visibility = Visibility.Collapsed;
                DiskMapQueryTextBox.Text = string.Empty;
                RebuildTreePreservingNav();
                Render();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The watched folder moved under us; the next manual scan will resync.
                DiskMapStatusText.Text = ex.Message;
            }
            finally
            {
                _busy = false;
            }
        }
    }

    private void DiskMapTurbo_Toggled(object sender, RoutedEventArgs e)
    {
        SettingsService.Update(s => s.UseMftTurboScan = DiskMapTurboCheckBox.IsChecked == true);
    }

    private async System.Threading.Tasks.Task<FolderScanSnapshot> ScanWithSettingsAsync(string path)
    {
        if (SettingsService.Current.UseMftTurboScan &&
            MftEnumerationService.IsAvailableFor(path))
        {
            return await MftEnumerationService.ScanFolderTurboAsync(path, requireTurbo: false);
        }

        return await FolderScanHistoryService.ScanFolderAsync(path);
    }

    private void DiskMapBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = LocalizationService.Get("DiskMapBrowse"),
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) == true)
        {
            DiskMapPathTextBox.Text = dialog.FolderName;
        }
    }

    private async void DiskMapScan_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        string path = DiskMapPathTextBox.Text.Trim();
        if (path.Length == 0 || !Directory.Exists(path))
        {
            DiskMapStatusText.Text = path;
            MessageBox.Show(this, path, LocalizationService.Get("DiskMap"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _busy = true;
        DiskMapScanBtn.IsEnabled = false;
        DiskMapBrowseBtn.IsEnabled = false;
        DiskMapStatusText.Text = LocalizationService.Get("DiskMapScanning");
        try
        {
            var snapshot = await ScanWithSettingsAsync(path);

            var previous = FolderScanHistoryService.LoadSnapshots(path);
            string diffText = string.Empty;
            if (previous.Count > 0)
            {
                var diff = FolderScanHistoryService.Diff(previous[^1], snapshot);
                string sign = diff.NetChangeBytes >= 0 ? "+" : "-";
                diffText = $" · {diff.Added.Count} + / {diff.Removed.Count} - / {diff.Changed.Count} Δ ({sign}{TargetFolderInfo.FormatBytes(Math.Abs(diff.NetChangeBytes))}) {LocalizationService.Get("DiskMapChangedSince")}";
            }

            FolderScanHistoryService.SaveSnapshot(snapshot);
            _snapshot = snapshot;
            _filteredEntries = null;
            DiskMapOffloadFilteredBtn.Visibility = Visibility.Collapsed;
            DiskMapQueryTextBox.Text = string.Empty;
            RebuildTreePreservingNav();

            DiskMapStatusText.Text =
                $"{snapshot.RootPath} — {TargetFolderInfo.FormatBytes(snapshot.TotalBytes)} · {snapshot.FileCount} {LocalizationService.Get("DiskMapFiles")}" +
                (snapshot.RefusedCount > 0 ? $" · {snapshot.RefusedCount} {LocalizationService.Get("DiskMapRefused")}" : string.Empty) +
                diffText;
            DiskMapEmptyText.Visibility = Visibility.Collapsed;
            Render();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, LocalizationService.Get("DiskMap"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _busy = false;
            DiskMapScanBtn.IsEnabled = true;
            DiskMapBrowseBtn.IsEnabled = true;
        }
    }

    private void RemoveEntryFromViews(string relativePath)
    {
        if (_snapshot == null)
        {
            return;
        }

        _snapshot.Entries.RemoveAll(e =>
            string.Equals(e.RelativePath, relativePath, StringComparison.OrdinalIgnoreCase));
        _filteredEntries?.RemoveAll(e =>
            string.Equals(e.RelativePath, relativePath, StringComparison.OrdinalIgnoreCase));
        _snapshot.TotalBytes = _snapshot.Entries.Sum(e => e.SizeBytes);
        _snapshot.FileCount = _snapshot.Entries.Count;
    }

    private void DiskMapQuery_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            DiskMapFilter_Click(sender, e);
            e.Handled = true;
        }
    }

    private void DiskMapAsk_Click(object sender, RoutedEventArgs e)
    {
        var translation = DiskQueryService.TranslatePlainWords(DiskMapQueryTextBox.Text);
        DiskMapQueryTextBox.Text = translation.Query;
        DiskMapStatusText.Text = LocalizationService.Get("DiskMapQueryTranslated") +
            (translation.IgnoredWords.Count > 0
                ? $" ({LocalizationService.Get("DiskMapQueryIgnored")}: {string.Join(", ", translation.IgnoredWords)})"
                : string.Empty);
    }

    private void DiskMapFilter_Click(object sender, RoutedEventArgs e)
    {
        if (_snapshot == null)
        {
            return;
        }

        string queryText = DiskMapQueryTextBox.Text.Trim();
        if (queryText.Length == 0)
        {
            _filteredEntries = null;
            DiskMapOffloadFilteredBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            var parsed = DiskQueryService.Parse(queryText);
            _filteredEntries = parsed.Apply(_snapshot.Entries);
            DiskMapOffloadFilteredBtn.Visibility = _filteredEntries.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            string ignored = parsed.IgnoredTokens.Count > 0
                ? $" · {LocalizationService.Get("DiskMapQueryIgnored")}: {string.Join(", ", parsed.IgnoredTokens)}"
                : string.Empty;
            DiskMapStatusText.Text =
                $"{_filteredEntries.Count} / {_snapshot.FileCount} {LocalizationService.Get("DiskMapQueryMatches")}{ignored}";
        }

        _nav.Clear();
        RebuildTreePreservingNav();
        Render();
    }

    private void RebuildTreePreservingNav()
    {
        if (_snapshot == null)
        {
            return;
        }

        var navPaths = _nav.Select(n => n.RelativePath).ToList();
        var root = FolderTreeBuilder.BuildTree(_snapshot.RootPath, _filteredEntries ?? _snapshot.Entries);
        FolderTreeBuilder.FoldChildren(root, maxChildren: 60);

        _nav.Clear();
        _nav.Add(root);
        foreach (string relative in navPaths.Skip(1))
        {
            var node = FindByRelativePath(root, relative);
            if (node == null || node.IsFile || node.IsFoldedOther)
            {
                break;
            }

            _nav.Add(node);
        }

        _selected = null;
        DiskMapRecycleBtn.IsEnabled = false;
        DiskMapOffloadBtn.IsEnabled = false;
        DiskMapMoveCredentialBtn.IsEnabled = false;
        DiskMapDetailsText.Text = string.Empty;
    }

    private static DiskFolderNode? FindByRelativePath(DiskFolderNode root, string relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
        {
            return root;
        }

        var current = root;
        foreach (string part in relativePath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var next = current.FindChild(part);
            if (next == null)
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    private void DiskMapCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Render();
    }

    private void DiskMapCredentials_Click(object sender, RoutedEventArgs e)
    {
        if (_snapshot == null)
        {
            return;
        }

        var found = MisplacedCredentialService.FindMisplaced(_snapshot);
        if (found.Count == 0)
        {
            DiskMapStatusText.Text = LocalizationService.Get("DiskMapCredentialNone");
            return;
        }

        DiskMapDetailsText.Text = string.Join("\n", found.Take(15).Select(f => f.RelativePath));
        DiskMapStatusText.Text = $"{found.Count} · {LocalizationService.Get("DiskMapCredentials")}";
    }

    private void DiskMapMoveCredential_Click(object sender, RoutedEventArgs e)
    {
        if (_selected == null || !_selected.IsFile || _snapshot == null)
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            LocalizationService.Get("DiskMapCredentialConfirm"),
            LocalizationService.Get("DiskMap"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        string home = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        var result = MisplacedCredentialService.MoveToHome(_selected.FullPath, _snapshot.RootPath, home);
        if (!result.Success)
        {
            DiskMapStatusText.Text = result.Detail;
            return;
        }

        string relative = _selected.RelativePath;
        RemoveEntryFromViews(relative);
        _snapshot.TotalBytes = _snapshot.Entries.Sum(entry => entry.SizeBytes);
        _snapshot.FileCount = _snapshot.Entries.Count;
        RebuildTreePreservingNav();
        DiskMapStatusText.Text = $"{LocalizationService.Get("DiskMapCredentialMoved")} {result.DestinationPath}";
        Render();
    }

    private async void DiskMapSteam_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        DiskMapSteamBtn.IsEnabled = false;
        try
        {
            var result = await SteamLibraryService.ScanSteamAsync();
            if (result.Games.Count == 0)
            {
                DiskMapStatusText.Text = LocalizationService.Get("DiskMapSteamNone");
                return;
            }

            long totalShader = result.Games.Sum(g => g.ShaderCacheBytes ?? 0);
            DiskMapStatusText.Text =
                $"{result.Games.Count} · {LocalizationService.Get("DiskMapSteamShader")}: {TargetFolderInfo.FormatBytes(totalShader)}";
            DiskMapDetailsText.Text = string.Join("\n", result.Games.Take(15).Select(g =>
                $"{g.Name} ({g.AppId}) — {TargetFolderInfo.FormatBytes(g.MeasuredInstallBytes ?? 0)}" +
                (g.ReportedSizeBytes.HasValue ? $" / Steam {TargetFolderInfo.FormatBytes(g.ReportedSizeBytes.Value)}" : string.Empty) +
                $" · {LocalizationService.Get("DiskMapSteamShader")} {TargetFolderInfo.FormatBytes(g.ShaderCacheBytes ?? 0)}"));
        }
        finally
        {
            _busy = false;
            DiskMapSteamBtn.IsEnabled = true;
        }
    }

    private void DiskMapExport_Click(object sender, RoutedEventArgs e)
    {
        if (_snapshot == null)
        {
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = LocalizationService.Get("DiskMapExport"),
            Filter = $"{LocalizationService.Get("DiskMapExportCsv")}|*.csv|{LocalizationService.Get("DiskMapExportSvg")}|*.svg|{LocalizationService.Get("DiskMapExportPng")}|*.png|{LocalizationService.Get("DiskMapExportTxt")}|*.txt",
            FilterIndex = 1,
            FileName = "deltempo-diskmap.csv",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            string extension = Path.GetExtension(dialog.FileName).ToLowerInvariant();
            switch (extension)
            {
                case ".csv":
                    File.WriteAllText(dialog.FileName, DiskScanExportService.ToCsv(_snapshot));
                    break;
                case ".svg":
                    File.WriteAllText(dialog.FileName, DiskScanExportService.ToSvgTreemap(_snapshot));
                    break;
                case ".txt":
                    File.WriteAllText(dialog.FileName, VolumeAccountingService.FormatReceipt(
                        VolumeAccountingService.ProbeVolume(_snapshot.RootPath, _snapshot.Entries, _snapshot.RefusedCount)));
                    break;
                case ".png":
                    SaveMapPng(dialog.FileName);
                    break;
                default:
                    DiskMapStatusText.Text = LocalizationService.Get("DiskMapExportFailed");
                    return;
            }

            DiskMapStatusText.Text = $"{LocalizationService.Get("DiskMapExported")} {dialog.FileName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiskMapStatusText.Text = $"{LocalizationService.Get("DiskMapExportFailed")} {ex.Message}";
        }
    }

    private void SaveMapPng(string filePath)
    {
        double w = DiskMapCanvas.ActualWidth;
        double h = DiskMapCanvas.ActualHeight;
        if (w <= 0 || h <= 0)
        {
            throw new InvalidOperationException("Map has no size to render.");
        }

        var renderTarget = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
        renderTarget.Render(DiskMapCanvas);

        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(renderTarget));
        using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write);
        encoder.Save(stream);
    }

    private void DiskMapCanvas_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            TogglePalette();
            e.Handled = true;
        }
    }

    private void TogglePalette()
    {
        if (DiskMapPalettePanel.Visibility == Visibility.Visible)
        {
            ClosePalette();
            return;
        }

        DiskMapPalettePanel.Visibility = Visibility.Visible;
        DiskMapPaletteInput.Text = string.Empty;
        RefreshPaletteItems(string.Empty);
        DiskMapPaletteInput.Focus();
    }

    private void ClosePalette()
    {
        DiskMapPalettePanel.Visibility = Visibility.Collapsed;
        DiskMapCanvas.Focus();
    }

    private void DiskMapPaletteInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        RefreshPaletteItems(DiskMapPaletteInput.Text);
    }

    private void DiskMapPaletteInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ClosePalette();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            RunPaletteItem(DiskMapPaletteList.SelectedItem as string);
            e.Handled = true;
        }
    }

    private void DiskMapPaletteList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBox list && list.SelectedItem is string item)
        {
            RunPaletteItem(item);
            e.Handled = true;
        }
    }

    private sealed record PaletteEntry(string Label, string Action);

    private List<PaletteEntry> BuildPaletteEntries(string filter)
    {
        var entries = new List<PaletteEntry>
        {
            new(LocalizationService.Get("DiskMapScan"), "scan"),
            new(LocalizationService.Get("DiskMapViewTreemap"), "view:TREEMAP"),
            new(LocalizationService.Get("DiskMapViewSunburst"), "view:SUNBURST"),
            new(LocalizationService.Get("DiskMapViewCircles"), "view:CIRCLES"),
            new(LocalizationService.Get("DiskMapViewCity"), "view:CITY"),
            new(LocalizationService.Get("DiskMapTrends"), "trends"),
            new(LocalizationService.Get("DiskMapVolume"), "volume"),
            new(LocalizationService.Get("DiskMapSteam"), "steam"),
            new(LocalizationService.Get("DiskMapNearDup"), "neardup"),
        };

        foreach (var budget in SettingsService.Current.FolderBudgets)
        {
            entries.Add(new PaletteEntry($"{LocalizationService.Get("DiskMapBudget")}: {budget.Path}", "budget"));
        }

        if (_snapshot != null)
        {
            foreach (var snapshot in SnapshotsForCurrentRoot().OrderByDescending(s => s.CreatedUtc).Take(5))
            {
                entries.Add(new PaletteEntry(
                    $"{LocalizationService.Get("DiskMapChangedSince")}: {snapshot.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm} · {TargetFolderInfo.FormatBytes(snapshot.Entries.Sum(en => en.SizeBytes))}",
                    "history"));
            }
        }

        string needle = filter.Trim();
        return needle.Length == 0
            ? entries
            : entries.Where(en => en.Label.Contains(needle, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void RefreshPaletteItems(string filter)
    {
        DiskMapPaletteList.ItemsSource = BuildPaletteEntries(filter).Select(en => en.Label).ToList();
        if (DiskMapPaletteList.Items.Count > 0)
        {
            DiskMapPaletteList.SelectedIndex = 0;
        }
    }

    private void RunPaletteItem(string? label)
    {
        if (label == null)
        {
            return;
        }

        var entry = BuildPaletteEntries(DiskMapPaletteInput.Text)
            .FirstOrDefault(en => en.Label == label);
        ClosePalette();
        if (entry == null)
        {
            return;
        }

        switch (entry.Action)
        {
            case "scan":
                DiskMapScan_Click(this, new RoutedEventArgs());
                break;
            case var view when view.StartsWith("view:", StringComparison.Ordinal):
                _viewMode = view[5..];
                Render();
                break;
            case "trends":
                DiskMapTrends_Click(this, new RoutedEventArgs());
                break;
            case "volume":
                DiskMapVolume_Click(this, new RoutedEventArgs());
                break;
            case "steam":
                DiskMapSteam_Click(this, new RoutedEventArgs());
                break;
            case "neardup":
                DiskMapNearDup_Click(this, new RoutedEventArgs());
                break;
            case "budget":
                DiskMapBudget_Click(this, new RoutedEventArgs());
                break;
            case "history":
                DiskMapStatusText.Text = label;
                break;
        }
    }

    private async void DiskMapOffloadFiltered_Click(object sender, RoutedEventArgs e)
    {
        if (_filteredEntries == null || _snapshot == null || _busy)
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = LocalizationService.Get("DiskMapOffload"),
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var sources = _filteredEntries
            .Select(entry => Path.Combine(_snapshot.RootPath, entry.RelativePath))
            .ToList();
        long total = _filteredEntries.Sum(entry => entry.SizeBytes);
        var confirm = MessageBox.Show(
            this,
            string.Format(
                CultureInfo.CurrentCulture,
                LocalizationService.Get("DiskMapOffloadFilteredConfirm"),
                sources.Count,
                TargetFolderInfo.FormatBytes(total)),
            LocalizationService.Get("DiskMap"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        _busy = true;
        DiskMapOffloadFilteredBtn.IsEnabled = false;
        try
        {
            var result = await OffloadService.OffloadFilesAsync(sources, dialog.FolderName);
            foreach (var item in result.Items.Where(i => i.Status == OffloadItemStatus.Offloaded))
            {
                string relative = Path.GetRelativePath(_snapshot.RootPath, item.SourcePath);
                RemoveEntryFromViews(relative);
            }

            DiskMapStatusText.Text =
                $"{result.SucceededCount}/{result.Items.Count} · {LocalizationService.Get("DiskMapOffloaded")}";
            RebuildTreePreservingNav();
            Render();
        }
        finally
        {
            _busy = false;
            DiskMapOffloadFilteredBtn.IsEnabled = true;
        }
    }

    private void DiskMapVolume_Click(object sender, RoutedEventArgs e)
    {
        if (_snapshot == null)
        {
            return;
        }

        var statement = VolumeAccountingService.ProbeVolume(
            _snapshot.RootPath, _snapshot.Entries, _snapshot.RefusedCount);
        MessageBox.Show(
            this,
            VolumeAccountingService.FormatReceipt(statement),
            LocalizationService.Get("DiskMapVolume"),
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void DiskMapClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void DiskMapOffload_Click(object sender, RoutedEventArgs e)
    {
        if (_selected == null || !_selected.IsFile || _snapshot == null || _busy)
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = LocalizationService.Get("DiskMapOffload"),
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            LocalizationService.Get("DiskMapOffloadConfirm"),
            LocalizationService.Get("DiskMap"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        string sourcePath = _selected.FullPath;
        string relative = _selected.RelativePath;
        _busy = true;
        DiskMapOffloadBtn.IsEnabled = false;
        DiskMapMoveCredentialBtn.IsEnabled = false;
        DiskMapRecycleBtn.IsEnabled = false;
        try
        {
            var result = await OffloadService.OffloadFilesAsync(new[] { sourcePath }, dialog.FolderName);
            var item = result.Items[0];
            if (item.Status == OffloadItemStatus.Offloaded)
            {
                RemoveEntryFromViews(relative);
                _snapshot.TotalBytes = _snapshot.Entries.Sum(entry => entry.SizeBytes);
                _snapshot.FileCount = _snapshot.Entries.Count;
                RebuildTreePreservingNav();
                DiskMapStatusText.Text = $"{LocalizationService.Get("DiskMapOffloaded")} {item.DestinationPath}";
                Render();
            }
            else
            {
                DiskMapStatusText.Text = $"{LocalizationService.Get("DiskMapOffloadFailed")} {item.Detail}";
                DiskMapOffloadBtn.IsEnabled = true;
                DiskMapRecycleBtn.IsEnabled = true;
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private void DiskMapUndoVault_Toggled(object sender, RoutedEventArgs e)
    {
        SettingsService.Update(s => s.UndoVaultEnabled = DiskMapUndoVaultCheckBox.IsChecked == true);
    }

    private async void DiskMapRecycle_Click(object sender, RoutedEventArgs e)
    {
        if (_selected == null || !_selected.IsFile || _snapshot == null)
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            LocalizationService.Get("DiskMapRecycleConfirm"),
            LocalizationService.Get("DiskMap"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        string recycledPath = _selected.FullPath;
        string relative = _selected.RelativePath;

        if (DiskMapUndoVaultCheckBox.IsChecked == true)
        {
            var protect = await UndoVaultService.ProtectFilesAsync(
                new[] { recycledPath }, configuredMaxBytes: SettingsService.Current.UndoVaultMaxBytes);
            if (!protect.Success)
            {
                DiskMapStatusText.Text = $"{LocalizationService.Get("DiskMapVaultFailed")} {protect.Detail}";
                return;
            }
        }

        if (!LargeFileHunterService.MoveToRecycleBin(recycledPath))
        {
            DiskMapStatusText.Text = LocalizationService.Get("DiskMapRecycleFailed");
            return;
        }

        RemoveEntryFromViews(relative);
        _snapshot.TotalBytes = _snapshot.Entries.Sum(entry => entry.SizeBytes);
        _snapshot.FileCount = _snapshot.Entries.Count;
        RebuildTreePreservingNav();
        Render();
    }

    private DiskFolderNode? CurrentNode => _nav.Count > 0 ? _nav[^1] : null;

    private void Render()
    {
        DiskMapCanvas.Children.Clear();
        RenderBreadcrumbs();
        var current = CurrentNode;
        DiskMapTrendsPanel.Visibility = _showTrends ? Visibility.Visible : Visibility.Collapsed;
        if (_showTrends)
        {
            RenderTrends();
        }

        if (current == null)
        {
            return;
        }

        double w = DiskMapCanvas.ActualWidth;
        double h = DiskMapCanvas.ActualHeight;
        if (w <= 20 || h <= 20)
        {
            return;
        }

        if (_viewMode == "CITY")
        {
            RenderCity(current, w, h);
            UpdateBudgetLine();
            return;
        }

        if (_viewMode == "SUNBURST")
        {
            RenderSunburst(current, w, h);
            UpdateBudgetLine();
            return;
        }

        if (_viewMode == "CIRCLES")
        {
            RenderCircles(current, w, h);
            UpdateBudgetLine();
            return;
        }

        var layout = TreemapLayoutEngine.CalculateTreeLayout(
            current, 0, 0, w, h,
            maxDepth: 3,
            minSubdivideWidth: 110,
            minSubdivideHeight: 80);

        foreach (var tile in layout.Tiles.Where(t => t.Depth == 1 || (t.Width >= 26 && t.Height >= 18)))
        {
            AddTile(tile);
        }

        UpdateBudgetLine();
    }

    private List<FolderScanSnapshot> SnapshotsForCurrentRoot()
    {
        var snapshots = _snapshot == null
            ? new List<FolderScanSnapshot>()
            : FolderScanHistoryService.LoadSnapshots(_snapshot.RootPath);
        if (_snapshot != null && (snapshots.Count == 0 || snapshots[^1].CreatedUtc != _snapshot.CreatedUtc))
        {
            snapshots.Add(_snapshot);
        }

        return snapshots;
    }

    private static bool SameFolderPath(string? a, string? b)
    {
        return a != null && b != null &&
            string.Equals(
                a.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                b.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateBudgetLine()
    {
        var current = CurrentNode;
        if (current == null || _snapshot == null)
        {
            DiskMapBudgetText.Text = string.Empty;
            return;
        }

        var snapshots = SnapshotsForCurrentRoot();
        var budget = SettingsService.Current.FolderBudgets
            .FirstOrDefault(b => SameFolderPath(b.Path, current.FullPath));

        if (budget != null)
        {
            var evaluation = FolderForecastService.EvaluateBudget(budget, snapshots);
            string text = $"{current.Name} — {TargetFolderInfo.FormatBytes(evaluation.UsedBytes)} / {TargetFolderInfo.FormatBytes(evaluation.LimitBytes)} ({evaluation.PercentUsed:0}%)";
            text += evaluation.Forecast.HasForecast && evaluation.Forecast.ProjectedExhaustionUtc.HasValue
                ? $" · {LocalizationService.Get("DiskMapBudgetBreach")} {evaluation.Forecast.ProjectedExhaustionUtc.Value.ToLocalTime():yyyy-MM-dd}"
                : $" · {evaluation.Forecast.Reason}";
            DiskMapBudgetText.Text = text;
            return;
        }

        var probe = FolderForecastService.EvaluateBudget(
            new FolderBudgetSetting { Path = current.FullPath, LimitBytes = long.MaxValue }, snapshots);
        DiskMapBudgetText.Text = probe.Forecast.HasForecast && probe.Forecast.ProjectedExhaustionUtc.HasValue
            ? $"{LocalizationService.Get("DiskMapForecast")}: +{TargetFolderInfo.FormatBytes(Math.Max(0, (long)probe.Forecast.BytesPerDay))}/day → {probe.Forecast.ProjectedExhaustionUtc.Value.ToLocalTime():yyyy-MM-dd}"
            : string.Empty;
    }

    private void DiskMapBudget_Click(object sender, RoutedEventArgs e)
    {
        var current = CurrentNode;
        if (current == null || current.IsFile || current.IsFoldedOther)
        {
            return;
        }

        string folderPath = current.FullPath;
        var existing = SettingsService.Current.FolderBudgets
            .FirstOrDefault(b => SameFolderPath(b.Path, folderPath));

        var dialog = new Window
        {
            Title = LocalizationService.Get("DiskMapBudget"),
            Owner = this,
            Width = 430,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (Brush)FindResource("CanvasDarkBrush"),
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = $"{folderPath}\n{TargetFolderInfo.FormatBytes(current.SizeBytes)}",
            Foreground = (Brush)FindResource("TextHighBrush"),
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = LocalizationService.Get("DiskMapBudgetPrompt"),
            Margin = new Thickness(0, 10, 0, 4),
            Foreground = (Brush)FindResource("TextMediumBrush"),
            TextWrapping = TextWrapping.Wrap,
        });

        var input = new TextBox
        {
            Text = existing != null ? TargetFolderInfo.FormatBytes(existing.LimitBytes) : "10GB",
            FontSize = 13,
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(0, 0, 0, 10),
        };
        panel.Children.Add(input);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        void AddButton(string content, bool isDefault, Action onClick)
        {
            var button = new Button
            {
                Content = content,
                Style = (Style)FindResource("PillButton"),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(8, 0, 0, 0),
                IsDefault = isDefault,
            };
            button.Click += (_, _) => onClick();
            buttons.Children.Add(button);
        }

        if (existing != null)
        {
            AddButton(LocalizationService.Get("DiskMapBudgetClear"), false, () =>
            {
                SettingsService.Update(s => s.FolderBudgets.RemoveAll(b => SameFolderPath(b.Path, folderPath)));
                dialog.Close();
                Render();
            });
        }

        AddButton(LocalizationService.Get("DiskMapClose"), false, () => dialog.Close());
        AddButton(LocalizationService.Get("DiskMapBudgetSave"), true, () =>
        {
            string text = input.Text.Trim();
            if (text.Length > 0 && char.IsDigit(text[^1]))
            {
                text += "GB";
            }

            long bytes = CleanerService.ParseSizeStringToBytes(text);
            if (bytes <= 0)
            {
                MessageBox.Show(dialog, text, LocalizationService.Get("DiskMapBudget"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SettingsService.Update(s =>
            {
                s.FolderBudgets.RemoveAll(b => SameFolderPath(b.Path, folderPath));
                s.FolderBudgets.Add(new FolderBudgetSetting { Path = folderPath, LimitBytes = bytes });
            });
            dialog.Close();
            Render();
        });

        panel.Children.Add(buttons);
        dialog.Content = panel;
        dialog.ShowDialog();
    }

    private void DiskMapNearDup_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _snapshot == null)
        {
            return;
        }

        _ = RunNearDuplicateScanAsync();
    }

    private async System.Threading.Tasks.Task RunNearDuplicateScanAsync()
    {
        var snapshot = _snapshot!;
        _busy = true;
        DiskMapStatusText.Text = LocalizationService.Get("DiskMapScanning");
        try
        {
            var images = snapshot.Entries
                .Where(entry => NearDuplicateImageService.IsImagePath(entry.RelativePath))
                .Select(entry => Path.Combine(snapshot.RootPath, entry.RelativePath))
                .ToList();
            var groups = await NearDuplicateImageService.FindNearDuplicatesAsync(images);
            if (groups.Count == 0)
            {
                DiskMapStatusText.Text = LocalizationService.Get("DiskMapNearDupNone");
                return;
            }

            DiskMapStatusText.Text = $"{groups.Count} · {LocalizationService.Get("DiskMapNearDup")}";
            DiskMapDetailsText.Text = string.Join("\n", groups.Take(8).Select(group =>
                string.Join("  ·  ", group.Files.Select(file =>
                    $"{Path.GetFileName(file.FilePath)} ({file.HammingToReference})"))));
        }
        finally
        {
            _busy = false;
        }
    }

    private void DiskMapTrends_Click(object sender, RoutedEventArgs e)
    {
        _showTrends = !_showTrends;
        Render();
    }

    private void RenderTrends()
    {
        DiskMapTrendsCanvas.Children.Clear();
        DiskMapTrendsTitle.Text = LocalizationService.Get("DiskMapTrends");
        var snapshots = SnapshotsForCurrentRoot();
        if (snapshots.Count == 0)
        {
            DiskMapTrendsSummary.Text = LocalizationService.Get("DiskMapScanning");
            return;
        }

        double w = Math.Max(200, DiskMapTrendsCanvas.ActualWidth);
        double h = DiskMapTrendsCanvas.ActualHeight;
        if (h <= 0)
        {
            h = 170;
        }

        var points = snapshots.Select(s =>
            (s.CreatedUtc, Bytes: (double)s.Entries.Sum(e => e.SizeBytes))).ToList();
        double maxBytes = Math.Max(1, points.Max(p => p.Bytes));
        double minBytes = Math.Min(0, points.Min(p => p.Bytes));
        double range = maxBytes - minBytes;
        if (range <= 0)
        {
            range = 1;
        }

        var polyline = new System.Windows.Shapes.Polyline
        {
            Stroke = new SolidColorBrush(Hex("#00F2B0")),
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
        };
        for (int i = 0; i < points.Count; i++)
        {
            double x = points.Count == 1 ? w / 2 : (i * (w - 24)) / (points.Count - 1) + 12;
            double y = h - 12 - (((points[i].Bytes - minBytes) / range) * (h - 24));
            polyline.Points.Add(new Point(x, y));
        }

        DiskMapTrendsCanvas.Children.Add(polyline);
        foreach (var point in polyline.Points)
        {
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 5,
                Height = 5,
                Fill = new SolidColorBrush(Hex("#00F2B0")),
            };
            Canvas.SetLeft(dot, point.X - 2.5);
            Canvas.SetTop(dot, point.Y - 2.5);
            DiskMapTrendsCanvas.Children.Add(dot);
        }

        var first = snapshots[0];
        var last = snapshots[^1];
        var diff = FolderScanHistoryService.Diff(first, last);
        string sign = diff.NetChangeBytes >= 0 ? "+" : "-";
        var forecast = FolderForecastService.ComputeForecast(
            snapshots, Math.Max(0, new DriveInfo(Path.GetPathRoot(last.RootPath) ?? last.RootPath).AvailableFreeSpace));
        DiskMapTrendsSummary.Text =
            $"{first.CreatedUtc.ToLocalTime():yyyy-MM-dd} → {last.CreatedUtc.ToLocalTime():yyyy-MM-dd} · " +
            $"{sign}{TargetFolderInfo.FormatBytes(Math.Abs(diff.NetChangeBytes))} · " +
            $"{diff.Added.Count} + / {diff.Removed.Count} - / {diff.Changed.Count} Δ" +
            (forecast.HasForecast && forecast.ProjectedExhaustionUtc.HasValue
                ? $" · {LocalizationService.Get("DiskMapForecast")}: {forecast.ProjectedExhaustionUtc.Value.ToLocalTime():yyyy-MM-dd}"
                : $" · {forecast.Reason}");
    }

    private void DiskMapViewMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string tag)
        {
            _viewMode = tag;
            Render();
        }
    }

    private void RenderSunburst(DiskFolderNode current, double w, double h)
    {
        double centerX = w / 2;
        double centerY = h / 2;
        double scale = Math.Min(w, h) / 2 * 0.98;
        var layout = SunburstLayoutEngine.Calculate(current, maxDepth: 3);

        foreach (var segment in layout.Segments.Where(s => s.Depth == 1 || s.OuterRadius * scale >= 34))
        {
            var node = segment.Node;
            bool isSelected = ReferenceEquals(node, _selected);
            var (background, borderBrush) = TileColors(node);
            var path = new System.Windows.Shapes.Path
            {
                Data = AnnularSectorGeometry(segment, centerX, centerY, scale),
                Fill = new SolidColorBrush(Hex(background)),
                Stroke = new SolidColorBrush(Hex(isSelected ? "#00F2B0" : borderBrush)),
                StrokeThickness = isSelected ? 2.5 : 1,
                Cursor = Cursors.Hand,
                ToolTip = BuildTooltip(node),
            };
            path.MouseLeftButtonDown += (s, ev) =>
            {
                OnTileClicked(node);
                ev.Handled = true;
            };
            DiskMapCanvas.Children.Add(path);
        }
    }

    private static PathGeometry AnnularSectorGeometry(SunburstSegment segment, double cx, double cy, double scale)
    {
        Point Polar(double radius, double angle)
        {
            return new Point(cx + (radius * scale * Math.Cos(angle)), cy + (radius * scale * Math.Sin(angle)));
        }

        bool largeArc = segment.Sweep > Math.PI;
        var figure = new PathFigure { StartPoint = Polar(segment.OuterRadius, segment.StartAngle), IsClosed = true };
        figure.Segments.Add(new ArcSegment
        {
            Point = Polar(segment.OuterRadius, segment.EndAngle),
            Size = new Size(segment.OuterRadius * scale, segment.OuterRadius * scale),
            SweepDirection = SweepDirection.Clockwise,
            IsLargeArc = largeArc,
        });

        if (segment.InnerRadius > 0.001)
        {
            figure.Segments.Add(new LineSegment { Point = Polar(segment.InnerRadius, segment.EndAngle) });
            figure.Segments.Add(new ArcSegment
            {
                Point = Polar(segment.InnerRadius, segment.StartAngle),
                Size = new Size(segment.InnerRadius * scale, segment.InnerRadius * scale),
                SweepDirection = SweepDirection.Counterclockwise,
                IsLargeArc = largeArc,
            });
        }
        else
        {
            figure.Segments.Add(new LineSegment { Point = new Point(cx, cy) });
        }

        var pathGeometry = new PathGeometry();
        pathGeometry.Figures.Add(figure);
        pathGeometry.Freeze();
        return pathGeometry;
    }

    private void RenderCircles(DiskFolderNode current, double w, double h)
    {
        double centerX = w / 2;
        double centerY = h / 2;
        double scale = Math.Min(w, h) / 2 * 0.98;
        var layout = CirclePackLayoutEngine.Calculate(current, maxDepth: 3);

        foreach (var tile in layout.Tiles.Where(t => t.Depth == 1 || t.Radius * scale >= 14))
        {
            var node = tile.Node;
            bool isSelected = ReferenceEquals(node, _selected);
            var (background, borderBrush) = TileColors(node);
            double radiusPx = tile.Radius * scale;
            var ellipse = new System.Windows.Shapes.Ellipse
            {
                Width = radiusPx * 2,
                Height = radiusPx * 2,
                Fill = new SolidColorBrush(Hex(background)),
                Stroke = new SolidColorBrush(Hex(isSelected ? "#00F2B0" : borderBrush)),
                StrokeThickness = isSelected ? 2.5 : 1,
                Cursor = Cursors.Hand,
                ToolTip = BuildTooltip(node),
            };
            ellipse.MouseLeftButtonDown += (s, ev) =>
            {
                OnTileClicked(node);
                ev.Handled = true;
            };
            Canvas.SetLeft(ellipse, centerX + ((tile.CenterX * scale) - radiusPx));
            Canvas.SetTop(ellipse, centerY + ((tile.CenterY * scale) - radiusPx));
            DiskMapCanvas.Children.Add(ellipse);

            if (radiusPx * 2 >= 58)
            {
                var label = new TextBlock
                {
                    Text = node.IsFoldedOther ? $"{node.Name} ({node.FoldedItemCount})" : node.Name,
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Hex("#F8FAFC")),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = (radiusPx * 2) - 10,
                    IsHitTestVisible = false,
                };
                Canvas.SetLeft(label, centerX + (tile.CenterX * scale) - ((radiusPx * 2 - 10) / 2));
                Canvas.SetTop(label, centerY + (tile.CenterY * scale) - 7);
                DiskMapCanvas.Children.Add(label);
            }
        }
    }

    private void RenderCity(DiskFolderNode current, double w, double h)
    {
        var layout = TreemapLayoutEngine.CalculateTreeLayout(current, 0, 0, 100, 100, maxDepth: 1);
        double maxHeight = Math.Min(h * 0.34, 220);
        var boxes = DiskCityGeometry.BuildBoxes(layout.Tiles, DateTime.UtcNow, maxHeight);

        double groundScaleX = (w * 0.86) / 200;
        double groundScaleY = groundScaleX * 0.5;
        double originX = w / 2;
        double originY = maxHeight + (h * 0.06);

        Point Project(double fx, double fy, double heightPx)
        {
            return new Point(
                originX + ((fx - fy) * groundScaleX),
                originY + ((fx + fy) * groundScaleY) - heightPx);
        }

        foreach (var box in boxes)
        {
            double x0 = box.FootprintX, y0 = box.FootprintY;
            double x1 = x0 + box.FootprintWidth, y1 = y0 + box.FootprintHeight;
            double bh = Math.Max(2, box.HeightPx);

            var a = Project(x0, y0, 0);
            var b = Project(x1, y0, 0);
            var c = Project(x1, y1, 0);
            var d = Project(x0, y1, 0);
            var aT = Project(x0, y0, bh);
            var bT = Project(x1, y0, bh);
            var cT = Project(x1, y1, bh);
            var dT = Project(x0, y1, bh);

            var (background, borderBrush) = TileColors(box.Node);
            bool isSelected = ReferenceEquals(box.Node, _selected);
            string stroke = isSelected ? "#00F2B0" : borderBrush;
            double strokeWidth = isSelected ? 2.5 : 1;

            void AddFace(Point[] points, double shadeFactor)
            {
                var polygon = new System.Windows.Shapes.Polygon
                {
                    Points = new PointCollection(points),
                    Fill = new SolidColorBrush(Shade(Hex(background), shadeFactor)),
                    Stroke = new SolidColorBrush(Hex(stroke)),
                    StrokeThickness = strokeWidth,
                    Cursor = Cursors.Hand,
                    ToolTip = BuildTooltip(box.Node),
                };
                polygon.MouseLeftButtonDown += (s, ev) =>
                {
                    OnTileClicked(box.Node);
                    ev.Handled = true;
                };
                DiskMapCanvas.Children.Add(polygon);
            }

            AddFace(new[] { d, c, cT, dT }, 0.55);
            AddFace(new[] { b, c, cT, bT }, 0.75);
            AddFace(new[] { aT, bT, cT, dT }, 1.18);

            if (box.FootprintWidth * groundScaleX > 64 && box.HeightPx > 4)
            {
                var center = Project(x0 + (box.FootprintWidth / 2), y0 + (box.FootprintHeight / 2), bh);
                var label = new TextBlock
                {
                    Text = box.Node.Name,
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Hex("#F8FAFC")),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = Math.Max(20, box.FootprintWidth * groundScaleX),
                    IsHitTestVisible = false,
                };
                Canvas.SetLeft(label, center.X - 30);
                Canvas.SetTop(label, center.Y - 14);
                DiskMapCanvas.Children.Add(label);
            }
        }
    }

    private static Color Shade(Color color, double factor)
    {
        byte Scale(byte component)
        {
            return (byte)Math.Clamp(component * factor, 0, 255);
        }

        return Color.FromRgb(Scale(color.R), Scale(color.G), Scale(color.B));
    }

    private void AddTile(TreeTile tile)
    {
        var node = tile.Node;
        double tileX = Math.Max(0, tile.X + 1.5);
        double tileY = Math.Max(0, tile.Y + 1.5);
        double tileW = Math.Max(2, tile.Width - 3);
        double tileH = Math.Max(2, tile.Height - 3);
        bool isSelected = ReferenceEquals(node, _selected);

        var (background, borderBrush) = TileColors(node);
        var border = new Border
        {
            Width = tileW,
            Height = tileH,
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(isSelected ? 2.5 : 1),
            Background = new SolidColorBrush(Hex(background)),
            BorderBrush = new SolidColorBrush(Hex(isSelected ? "#00F2B0" : borderBrush)),
            Cursor = Cursors.Hand,
            ClipToBounds = true,
            ToolTip = BuildTooltip(node),
        };

        if (tileW > 58 && tileH > 30)
        {
            var panel = new StackPanel
            {
                Margin = new Thickness(5, 4, 5, 4),
                VerticalAlignment = VerticalAlignment.Center,
            };
            panel.Children.Add(new TextBlock
            {
                Text = node.IsFoldedOther ? $"{node.Name} ({node.FoldedItemCount})" : node.Name,
                FontSize = tileW > 110 ? 11 : 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Hex("#F8FAFC")),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = Math.Max(10, tileW - 10),
            });
            if (tileH > 54)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = TargetFolderInfo.FormatBytes(node.SizeBytes),
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Hex("#94A3B8")),
                    Margin = new Thickness(0, 1, 0, 0),
                });
            }

            border.Child = panel;
        }

        border.MouseLeftButtonDown += (s, ev) =>
        {
            OnTileClicked(node);
            ev.Handled = true;
        };

        Canvas.SetLeft(border, tileX);
        Canvas.SetTop(border, tileY);
        DiskMapCanvas.Children.Add(border);
    }

    private string BuildTooltip(DiskFolderNode node)
    {
        string extra = node.IsFoldedOther
            ? $"\n{node.FoldedItemCount} {LocalizationService.Get("DiskMapFiles")}"
            : string.Empty;

        if (!node.IsFile && !node.IsFoldedOther && _snapshot != null && node.SizeBytes >= 1024L * 1024 * 1024)
        {
            var entries = (_filteredEntries ?? _snapshot.Entries).Where(e =>
                node.RelativePath.Length == 0 ||
                e.RelativePath.StartsWith(node.RelativePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            var scale = HumanScaleService.Describe(entries);
            if (scale != null)
            {
                string kindLabel = LocalizationService.Get(scale.Kind switch
                {
                    MediaKind.Photo => "DiskMapHumanPhotos",
                    MediaKind.Video => "DiskMapHumanVideos",
                    _ => "DiskMapHumanAudio",
                });
                extra += "\n" + string.Format(
                    CultureInfo.CurrentCulture,
                    LocalizationService.Get("DiskMapHuman"),
                    scale.Count,
                    kindLabel,
                    TargetFolderInfo.FormatBytes(scale.AverageBytes));
            }
        }

        return $"{node.Name}\n{LocalizationService.Get("DiskMapSize")}: {TargetFolderInfo.FormatBytes(node.SizeBytes)}{extra}\n{node.FullPath}";
    }

    private void OnTileClicked(DiskFolderNode node)
    {
        if (node.IsFile)
        {
            _selected = node;
            DiskMapRecycleBtn.IsEnabled = true;
            DiskMapOffloadBtn.IsEnabled = true;
            DiskMapMoveCredentialBtn.IsEnabled = _snapshot != null &&
                MisplacedCredentialService.FindMisplaced(_snapshot).Any(f =>
                    string.Equals(f.RelativePath, node.RelativePath, StringComparison.OrdinalIgnoreCase));
            var current = CurrentNode;
            double percent = current != null && current.SizeBytes > 0
                ? node.SizeBytes * 100d / current.SizeBytes
                : 0d;
            DiskMapDetailsText.Text =
                $"{node.Name} — {LocalizationService.Get("DiskMapSize")}: {TargetFolderInfo.FormatBytes(node.SizeBytes)} ({percent.ToString("0.0", CultureInfo.CurrentCulture)}%)\n" +
                $"{LocalizationService.Get("DiskMapModified")}: {node.LastWriteUtc.ToLocalTime():yyyy-MM-dd HH:mm}\n{node.FullPath}";

            if (_snapshot != null)
            {
                var sizes = _snapshot.Entries.Select(e => e.SizeBytes).ToList();
                var inputs = ReclaimScoreService.CreateInputsForFile(
                    node.FullPath,
                    ReclaimScoreService.ComputeSizePercentile(sizes, node.SizeBytes),
                    node.LastAccessUtc == default ? null : node.LastAccessUtc,
                    lastUsedEstimated: node.LastAccessUtc == node.LastWriteUtc,
                    regenerable: null,
                    duplicateExists: null);
                var scored = ReclaimScoreService.Evaluate(inputs);
                DiskMapDetailsText.Text +=
                    $"\n{LocalizationService.Get("DiskMapReclaim")}: {(scored.Score.HasValue ? $"{scored.Score}/100 · {scored.Confidence}" : "—")}" +
                    (scored.MissingSignals.Count > 0 ? $" ({string.Join(", ", scored.MissingSignals)})" : string.Empty);
            }

            Render();
            return;
        }

        if (node.IsFoldedOther)
        {
            _selected = node;
            DiskMapRecycleBtn.IsEnabled = false;
            DiskMapOffloadBtn.IsEnabled = false;
            DiskMapMoveCredentialBtn.IsEnabled = false;
            DiskMapDetailsText.Text =
                $"{node.Name} — {node.FoldedItemCount} {LocalizationService.Get("DiskMapFiles")} · {TargetFolderInfo.FormatBytes(node.SizeBytes)}";
            Render();
            return;
        }

        _nav.Add(node);
        _selected = null;
        DiskMapRecycleBtn.IsEnabled = false;
        DiskMapOffloadBtn.IsEnabled = false;
        DiskMapMoveCredentialBtn.IsEnabled = false;
        DiskMapDetailsText.Text = string.Empty;
        Render();
    }

    private void RenderBreadcrumbs()
    {
        DiskMapBreadcrumbPanel.Children.Clear();
        for (int i = 0; i < _nav.Count; i++)
        {
            int index = i;
            if (i > 0)
            {
                DiskMapBreadcrumbPanel.Children.Add(new TextBlock
                {
                    Text = "›",
                    Margin = new Thickness(4, 2, 4, 0),
                    Foreground = new SolidColorBrush(Hex("#64748B")),
                });
            }

            var button = new Button
            {
                Content = _nav[i].Name,
                Style = (Style)FindResource("PillButton"),
                Padding = new Thickness(9, 3, 9, 3),
                FontSize = 11.5,
            };
            button.Click += (s, ev) =>
            {
                _nav.RemoveRange(index + 1, _nav.Count - index - 1);
                _selected = null;
                DiskMapRecycleBtn.IsEnabled = false;
                DiskMapOffloadBtn.IsEnabled = false;
                DiskMapMoveCredentialBtn.IsEnabled = false;
                DiskMapDetailsText.Text = string.Empty;
                Render();
            };
            DiskMapBreadcrumbPanel.Children.Add(button);
        }
    }

    private static Color Hex(string hex)
    {
        return (Color)ColorConverter.ConvertFromString(hex);
    }

    private static (string Background, string Border) TileColors(DiskFolderNode node)
    {
        if (node.IsFoldedOther)
        {
            return ("#171310", "#8A6D3B");
        }

        if (!node.IsFile)
        {
            return ("#0D1B26", "#2E7D8C");
        }

        return Path.GetExtension(node.Name).ToLowerInvariant() switch
        {
            ".mp4" or ".mkv" or ".avi" or ".mov" or ".wmv" or ".webm" => ("#21152E", "#8B5CF6"),
            ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".webp" or ".heic" => ("#2A2111", "#D9A441"),
            ".mp3" or ".wav" or ".flac" or ".aac" or ".ogg" => ("#2E1522", "#DB2777"),
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".iso" => ("#2A1E11", "#EA8C3C"),
            ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt" => ("#12233D", "#4F83CC"),
            ".exe" or ".msi" or ".dll" or ".sys" => ("#2A1114", "#D64550"),
            ".cs" or ".ts" or ".js" or ".py" or ".json" or ".cpp" or ".h" => ("#12291C", "#3FA46A"),
            _ => ("#151A21", "#54677D"),
        };
    }
}
