using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WinTempCleaner.Core.AiClean;

/// <summary>
/// Operations the AI Clean presentation layer needs. The interface exists so the
/// modal workflow can be unit-tested with a deterministic fake service.
/// </summary>
public interface IAiCleanService
{
    Task<IReadOnlyList<AiCleanDriveInfo>> GetDrivesAsync(CancellationToken ct = default);

    Task<AiCleanScanResult> ScanAsync(
        string volumeRoot,
        Action<AiCleanProgress>? progress = null,
        CancellationToken ct = default);

    Task<AiCleanNarration> RequestNarrationAsync(
        AiCleanScanResult scan,
        CancellationToken ct = default);

    Task<AiCleanGreeting> GenerateGreetingAsync(
        AiCleanGreetingContext context,
        CancellationToken ct = default);

    AiCleanPlanValidationResult ConfirmPlan(
        AiCleanScanResult scan,
        IEnumerable<string>? selectedScopeIds);

    Task<AiCleanReport> ExecuteAsync(
        AiCleanConfirmedPlan confirmedPlan,
        Action<AiCleanProgress>? progress = null,
        CancellationToken ct = default);
}
