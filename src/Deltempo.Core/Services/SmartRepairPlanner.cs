using System;
using System.Collections.Generic;

namespace WinTempCleaner.Services;

/// <summary>
/// Turns a quick health assessment into the smallest set of repairs that could help.
/// Resets (network, Windows Update, WinSxS ResetBase) are deliberately excluded: they
/// are separate, destructive decisions and are never part of Smart Repair.
/// </summary>
public static class SmartRepairPlanner
{
    public static IReadOnlyList<RepairToolType> Plan(SystemHealthAssessmentResult? assessment)
    {
        if (assessment == null) return Array.Empty<RepairToolType>();

        var plan = new List<RepairToolType>(3);
        if (!assessment.ComponentStoreHealthy) plan.Add(RepairToolType.DismRestoreHealth);
        if (!assessment.SystemFilesHealthy) plan.Add(RepairToolType.SfcScan);
        if (!assessment.FilesystemHealthy) plan.Add(RepairToolType.ChkdskScan);
        return plan;
    }

    public static string Reason(RepairToolType tool) => tool switch
    {
        RepairToolType.DismRestoreHealth => "Repair Windows components — corruption detected",
        RepairToolType.SfcScan => "Check system files — damaged files detected",
        RepairToolType.ChkdskScan => "Check disk for errors — filesystem flag detected",
        _ => "Windows check"
    };
}
