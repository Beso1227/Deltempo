using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace WinTempCleaner.Core.Diagnostics;

/// <summary>How hard a bulk parallel walk is allowed to work.</summary>
public enum ScanBudgetMode
{
    Eco,
    Balanced,
    Turbo,
    Automatic,
}

/// <summary>
/// Resolves an effective degree of parallelism for background walks.
/// Explicit modes are fractions of the logical core count (Eco 25%,
/// Balanced 50%, Turbo 90%); Automatic follows battery state:
/// one step lower on battery, Eco under critical battery. The
/// result is always at least 1 and never above the core count.
/// </summary>
public static class ScanGovernor
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryFullLifetime;
        public uint BatteryLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    public static int LogicalProcessorCount => Math.Max(1, Environment.ProcessorCount);

    public static ScanBudgetMode ResolveEffective(
        ScanBudgetMode configured,
        bool onBattery,
        bool criticalBattery)
    {
        return configured switch
        {
            ScanBudgetMode.Eco => ScanBudgetMode.Eco,
            ScanBudgetMode.Balanced => ScanBudgetMode.Balanced,
            ScanBudgetMode.Turbo => ScanBudgetMode.Turbo,
            _ => ResolveAutomatic(onBattery, criticalBattery),
        };
    }

    private static ScanBudgetMode ResolveAutomatic(bool onBattery, bool criticalBattery)
    {
        if (criticalBattery)
        {
            return ScanBudgetMode.Eco;
        }

        return onBattery ? ScanBudgetMode.Balanced : ScanBudgetMode.Turbo;
    }

    public static int DegreeFor(ScanBudgetMode effective)
    {
        int cores = LogicalProcessorCount;
        double fraction = effective switch
        {
            ScanBudgetMode.Eco => 0.25,
            ScanBudgetMode.Balanced => 0.50,
            _ => 0.90,
        };
        return Math.Clamp((int)Math.Round(cores * fraction), 1, cores);
    }

    public static ParallelOptions CreateOptions(
        ScanBudgetMode configured,
        CancellationToken cancellationToken = default,
        bool? onBatteryOverride = null,
        bool? criticalBatteryOverride = null)
    {
        bool onBattery = onBatteryOverride ?? IsOnBattery();
        bool critical = criticalBatteryOverride ?? IsCriticalBattery(onBattery);
        var effective = ResolveEffective(configured, onBattery, critical);
        return new ParallelOptions
        {
            MaxDegreeOfParallelism = DegreeFor(effective),
            CancellationToken = cancellationToken,
        };
    }

    public static bool IsOnBattery()
    {
        try
        {
            if (GetSystemPowerStatus(out var status))
            {
                return status.ACLineStatus == 0 && status.BatteryFlag != 128;
            }
        }
        catch (Exception)
        {
            // Battery state is advisory; a failed probe reads as plugged in.
        }

        return false;
    }

    private static bool IsCriticalBattery(bool onBattery)
    {
        if (!onBattery)
        {
            return false;
        }

        try
        {
            if (GetSystemPowerStatus(out var status))
            {
                // 255 means "unknown"; only a real low reading is critical.
                return status.BatteryLifePercent != 255 && status.BatteryLifePercent <= 10;
            }
        }
        catch (Exception)
        {
            return false;
        }

        return false;
    }
}
