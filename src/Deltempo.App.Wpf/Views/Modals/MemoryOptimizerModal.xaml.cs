using System.Windows;
using System.Windows.Controls;
using WinTempCleaner.Models;
using WinTempCleaner.Services;

namespace WinTempCleaner.Views.Modals;

public partial class MemoryOptimizerModal : UserControl
{
    public event Action<string, LogLevel>? LogRequested;
    public event Action? TelemetryRefreshRequested;
    public event Action? Closed;

    public MemoryOptimizerModal()
    {
        InitializeComponent();
    }

    public void Open()
    {
        SoundService.PlayClickSound();
        Visibility = Visibility.Visible;
        RefreshData();
    }

    public void CloseModal()
    {
        SoundService.PlayClickSound();
        Visibility = Visibility.Collapsed;
        TelemetryRefreshRequested?.Invoke();
        Closed?.Invoke();
    }

    private void CloseMemoryCleanerModal_Click(object sender, RoutedEventArgs e)
    {
        CloseModal();
    }

    public void RefreshData()
    {
        try
        {
            UpdateTelemetry();
            var snapshots = MemoryOptimizerService.GetMemoryAreaSnapshots();
            MemoryAreaItemsControl.ItemsSource = snapshots;

            int available = snapshots.Count(s => s.IsAvailableOnThisOs);
            MemoryModalStatusText.Text = $"{snapshots.Count} memory areas · {available} available to clean";
        }
        catch (Exception ex)
        {
            LogRequested?.Invoke($"Failed to refresh memory zones: {ex.Message}", LogLevel.Warning);
        }
    }

    public void UpdateTelemetry(MemoryInfo? mem = null)
    {
        try
        {
            mem ??= MemoryOptimizerService.GetMemoryInfo();
            if (ModalTotalRamText != null)
                ModalTotalRamText.Text = mem.FormattedTotal;
            if (ModalUsedRamText != null)
                ModalUsedRamText.Text = $"{mem.FormattedUsed} ({mem.UsedPercent:F0}%) In Use";
            if (ModalStandbyCacheText != null)
                ModalStandbyCacheText.Text = mem.FormattedSystemCache;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[Deltempo] Telemetry update suppressed: {ex.Message}");
        }
    }

    private void SelectAllMemoryZones_Click(object sender, RoutedEventArgs e)
    {
        SoundService.PlayClickSound();
        if (MemoryAreaItemsControl.ItemsSource is IEnumerable<MemoryAreaSnapshot> list)
        {
            foreach (var item in list) item.IsSelected = true;
            MemoryAreaItemsControl.Items.Refresh();
        }
    }

    private void DeselectAllMemoryZones_Click(object sender, RoutedEventArgs e)
    {
        SoundService.PlayClickSound();
        if (MemoryAreaItemsControl.ItemsSource is IEnumerable<MemoryAreaSnapshot> list)
        {
            foreach (var item in list) item.IsSelected = false;
            MemoryAreaItemsControl.Items.Refresh();
        }
    }

    private async void QuickTrimWorkingSets_Click(object sender, RoutedEventArgs e)
    {
        SoundService.PlayClickSound();
        LogRequested?.Invoke("[Memory] Trimming cached memory from background apps...", LogLevel.Info);
        var res = await MemoryOptimizerService.OptimizeAreaAsync(MemoryTargetType.WorkingSet);
        if (res.Success)
        {
            LogRequested?.Invoke($"Trimmed cached memory across {res.ProcessesOptimized ?? 0} background apps. Nothing was closed; pages are re-read when needed.", LogLevel.Success);
            RefreshData();
            TelemetryRefreshRequested?.Invoke();
        }
        else
        {
            LogRequested?.Invoke($"Working sets trim failed: {res.ErrorMessage}", LogLevel.Error);
        }
    }

    private async void MemorySmartClean_Click(object sender, RoutedEventArgs e)
    {
        MemorySmartCleanBtn.IsEnabled = false;
        MemoryModalStatusText.Text = "Smart Clean running...";
        SoundService.PlayClickSound();

        try
        {
            var result = await MemoryOptimizerService.OptimizeRamAsync(
                MemoryOptimizerService.SafeSmartTargetTypes());
            LogRequested?.Invoke(
                $"[Smart Clean] Cleared {result.SucceededTargetCount}/{result.RequestedTargetCount} cached-memory areas in {result.ExecutionTimeMs}ms. " +
                $"Available RAM moved {result.FormattedMeasuredDelta}. Nothing was closed.",
                LogLevel.Success);
            RefreshData();
            TelemetryRefreshRequested?.Invoke();
        }
        catch (Exception ex)
        {
            LogRequested?.Invoke($"Smart Clean error: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            MemorySmartCleanBtn.IsEnabled = true;
            MemoryModalStatusText.Text = "Ready";
        }
    }

    private async void PurgeSelectedZones_Click(object sender, RoutedEventArgs e)
    {
        if (MemoryAreaItemsControl.ItemsSource is not IEnumerable<MemoryAreaSnapshot> list)
            return;

        var selected = list.Where(s => s.IsSelected && s.IsAvailableOnThisOs).Select(s => s.Target).ToArray();
        if (selected.Length == 0)
        {
            LogRequested?.Invoke("Select at least one memory area to clean.", LogLevel.Warning);
            return;
        }

        PurgeSelectedZonesBtn.IsEnabled = false;
        PurgeSelectedZonesBtn.Content = "Cleaning...";
        SoundService.PlayClickSound();

        try
        {
            var result = await MemoryOptimizerService.OptimizeRamAsync(selected);
            LogRequested?.Invoke($"[Memory] Cleaned {result.SucceededTargetCount}/{result.RequestedTargetCount} selected areas in {result.ExecutionTimeMs}ms. Available RAM moved {result.FormattedMeasuredDelta}; cleared pages are re-read from disk on demand.", LogLevel.Success);
            RefreshData();
            TelemetryRefreshRequested?.Invoke();
        }
        catch (Exception ex)
        {
            LogRequested?.Invoke($"Memory clean error: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            PurgeSelectedZonesBtn.IsEnabled = true;
            PurgeSelectedZonesBtn.Content = "Clean Selected";
        }
    }

    private async void PerAreaBoostButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not MemoryTargetType target)
            return;

        btn.IsEnabled = false;
        string areaName = (MemoryAreaItemsControl.ItemsSource as IEnumerable<MemoryAreaSnapshot>)?
            .FirstOrDefault(s => s.Target == target)?.DisplayName ?? target.ToString();
        MemoryModalStatusText.Text = $"Cleaning {areaName}...";
        SoundService.PlayClickSound();

        try
        {
            var result = await MemoryOptimizerService.OptimizeAreaAsync(target);
            if (result.Success)
            {
                LogRequested?.Invoke($"Cleaned {areaName}. Cleared pages are re-read from disk when needed.", LogLevel.Success);
                RefreshData();
                TelemetryRefreshRequested?.Invoke();
            }
            else
            {
                LogRequested?.Invoke($"Could not clean {areaName}: {result.ErrorMessage}", LogLevel.Error);
            }
        }
        catch (Exception ex)
        {
            LogRequested?.Invoke($"Could not clean {areaName}: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            btn.IsEnabled = true;
            MemoryModalStatusText.Text = "Ready";
        }
    }
}
