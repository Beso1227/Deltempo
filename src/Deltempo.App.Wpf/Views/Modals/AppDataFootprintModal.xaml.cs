using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using WinTempCleaner.ViewModels;

namespace WinTempCleaner.Views.Modals;

/// <summary>
/// READ-ONLY view of where AppData space goes.
///
/// There is deliberately no delete affordance in this surface. It renders
/// <see cref="AppDataFootprintEntry"/> rows and nothing else - no selection state, no
/// checkbox, no clean button - because a report that can delete is not a report. Users who want
/// a row cleaned are pointed at the existing scope that already covers it.
/// </summary>
public partial class AppDataFootprintModal : UserControl
{
    private readonly ObservableCollection<FootprintRow> _rows = new();
    private bool _measuring;
    private CancellationTokenSource? _measureCts;

    public event Action<string, LogLevel>? LogRequested;
    public event Action? Closed;

    public AppDataFootprintModal()
    {
        InitializeComponent();
        FootprintItemsControl.ItemsSource = _rows;
    }

    /// <summary>Opens the modal and kicks off the first measurement.</summary>
    public void PopulateAndOpen()
    {
        Visibility = Visibility.Visible;
        SoundService.PlayClickSound();
        _ = MeasureAsync();
    }

    public void CloseModal()
    {
        // Stop any in-flight measurement instead of leaving it walking the
        // profile detached behind a closed modal.
        _measureCts?.Cancel();
        Visibility = Visibility.Collapsed;
        SoundService.PlayClickSound();
        Closed?.Invoke();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => CloseModal();

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await MeasureAsync();

    /// <summary>
    /// Measures off the UI thread: Analyze walks every top-level folder in three AppData trees
    /// recursively, which is far too slow to block the dispatcher on.
    /// </summary>
    private async Task MeasureAsync()
    {
        if (_measuring) return;
        _measuring = true;

        var cts = new CancellationTokenSource();
        _measureCts = cts;

        RefreshBtn.IsEnabled = false;
        FootprintSummaryText.Text = "Measuring AppData…";
        FootprintFooterText.Text = "Scanning Roaming, Local and LocalLow. Large profiles take a moment.";

        try
        {
            var entries = await Task.Run(() => AppDataFootprintService.Analyze(cts.Token), cts.Token);

            _rows.Clear();
            foreach (var row in BuildRows(entries))
            {
                _rows.Add(row);
            }

            long total = entries.Sum(e => e.SizeBytes);
            FootprintSummaryText.Text = entries.Count == 0
                ? "No AppData folders could be measured."
                : $"{Models.TargetFolderInfo.FormatBytes(total)} across {entries.Count:N0} folders";

            foreach (var group in entries.GroupBy(e => e.RootLabel).OrderByDescending(g => g.Sum(e => e.SizeBytes)))
            {
                LogRequested?.Invoke(
                    $"AppData report - {group.Key}: {Models.TargetFolderInfo.FormatBytes(group.Sum(e => e.SizeBytes))} across {group.Count()} folders",
                    LogLevel.Info);
            }

            FootprintFooterText.Text = "Nothing in this list is selected. Close to return to the Cleaner.";
        }
        catch (OperationCanceledException)
        {
            // Closed (or superseded) mid-measurement: nothing to render.
        }
        catch (Exception ex)
        {
            FootprintSummaryText.Text = "The AppData report could not be completed.";
            FootprintFooterText.Text = ex.Message;
            LogRequested?.Invoke($"AppData footprint report failed: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            if (ReferenceEquals(_measureCts, cts))
            {
                _measureCts = null;
            }
            cts.Dispose();
            RefreshBtn.IsEnabled = true;
            _measuring = false;
        }
    }

    private IEnumerable<FootprintRow> BuildRows(IReadOnlyCollection<AppDataFootprintEntry> entries)
    {
        // All measurement, badge and share logic lives in Core and is unit-tested there.
        // This method only maps the row palette to the active theme's resources.
        foreach (var row in WorkspacePresentation.BuildFootprintRows(entries))
        {
            yield return new FootprintRow(
                row,
                ResolveBrush(row.BarColor),
                ResolveBrush(row.BadgeForeground),
                ResolveBrush(row.BadgeBackground));
        }
    }

    private Brush ResolveBrush(string hex)
    {
        string? key = hex.ToUpperInvariant() switch
        {
            "#F59E0B" => "AmberWarningBrush",
            "#2A1E16" => "WarningSurfaceBrush",
            "#10B981" => "SuccessAccentBrush",
            "#12241C" => "SuccessSurfaceBrush",
            "#94A3B8" => "TextMutedBrush",
            "#1B232C" => "SurfaceSubCardBrush",
            "#64748B" => "TextMutedBrush",
            _ => null
        };
        if (key != null && TryFindResource(key) is Brush themed)
            return themed;

        try
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
        catch
        {
            return Brushes.Gray;
        }
    }

    /// <summary>
    /// Presentation-only row. One-way data, no setters, so nothing here can be turned into a
    /// deletion target.
    /// </summary>
    private sealed record FootprintRow(
        string DisplayName,
        string Path,
        string FormattedSize,
        double SharePercent,
        string BadgeText,
        Brush BadgeForeground,
        Brush BadgeBackground,
        Brush BarBrush)
    {
        // One mapping point between the testable Core row and the brush-carrying WPF row.
        public FootprintRow(
            WorkspacePresentation.FootprintRowData data,
            Brush barBrush,
            Brush badgeForeground,
            Brush badgeBackground)
            : this(data.Name, data.Path, data.FormattedSize, data.SharePercent,
                   data.BadgeText, badgeForeground, badgeBackground, barBrush)
        {
        }
    }
}
