using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Services;

namespace WinTempCleaner.Services;

/// <summary>
/// One measured dossier an agent (or a script) can consume in a
/// single call: drive, memory, volume accounting, snapshot
/// forecasts, folder budgets, recent incidents — plus, in deep
/// mode, duplicate totals and Steam shader caches. Every value is
/// measured or carries an explicit unavailable reason; nothing is
/// estimated silently. This is the payload behind
/// `deltempo report --json` and the MCP `get_health_report` tool.
/// </summary>
public static class HealthReportService
{
    public const string SchemaVersion = "pc-health-report/v1";

    public sealed class Options
    {
        public bool Deep { get; set; }
        public string? RootPath { get; set; }
        public long DuplicateMinBytes { get; set; } = 1024 * 1024;
    }

    public static async Task<object> BuildAsync(Options options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        string root = string.IsNullOrWhiteSpace(options.RootPath)
            ? (Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\")
            : Path.GetFullPath(options.RootPath);

        var drive = DriveTelemetryService.GetSystemDriveTelemetry();
        var memory = MemoryOptimizerService.GetMemoryInfo();
        var accounting = VolumeAccountingService.ProbeVolume(root);

        var snapshots = FolderScanHistoryService.LoadSnapshots(root);
        var forecast = FolderForecastService.ComputeForecast(
            snapshots,
            Math.Max(0, drive.FreeBytes));

        var budgets = new List<object>();
        foreach (var budget in SettingsService.Current.FolderBudgets)
        {
            try
            {
                var evaluation = FolderForecastService.EvaluateBudget(budget, snapshots);
                budgets.Add(new
                {
                    path = DiagnosticRedactor.RedactPath(budget.Path),
                    limitBytes = evaluation.LimitBytes,
                    usedBytes = evaluation.UsedBytes,
                    percentUsed = Math.Round(evaluation.PercentUsed, 2),
                    overBudget = evaluation.IsOverBudget,
                    breachProjected = evaluation.Forecast.HasForecast
                        ? evaluation.Forecast.ProjectedExhaustionUtc?.ToString("o")
                        : null,
                    forecastReason = evaluation.Forecast.HasForecast ? null : evaluation.Forecast.Reason,
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                budgets.Add(new
                {
                    path = DiagnosticRedactor.RedactPath(budget.Path),
                    unavailable = $"budget evaluation failed: {ex.Message}",
                });
            }
        }

        object? volume = new
        {
            rootPath = DiagnosticRedactor.RedactPath(accounting.RootPath),
            totalBytes = accounting.TotalBytes,
            freeBytes = accounting.FreeBytes,
            usedBytes = accounting.UsedBytes,
            unaccountedBytes = accounting.UnaccountedBytes,
            balances = accounting.Balances,
            lines = accounting.Lines.Select(l => new
            {
                name = l.Name,
                bytes = l.Bytes,
                note = string.IsNullOrEmpty(l.Note) ? null : DiagnosticRedactor.Redact(l.Note),
                countedInBalance = l.CountedInBalance,
            }).ToList(),
        };

        object? duplicates = null;
        object? steam = null;
        if (options.Deep)
        {
            duplicates = await BuildDuplicatesSummaryAsync(root, options.DuplicateMinBytes, cancellationToken).ConfigureAwait(false);
            steam = await BuildSteamSummaryAsync(cancellationToken).ConfigureAwait(false);
        }

        return new
        {
            schema = SchemaVersion,
            generatedUtc = DateTimeOffset.UtcNow.ToString("o"),
            deep = options.Deep,
            app = new
            {
                version = ResolveVersion(),
                operatingSystem = RuntimeInformation.OSDescription,
                architecture = RuntimeInformation.OSArchitecture.ToString(),
                isElevated = IsElevated(),
                diagnosticLoggingEnabled = LiveDiagnostics.IsEnabled,
            },
            drive = drive.MeasurementSucceeded
                ? (object)new
                {
                    driveLetter = drive.DriveLetter,
                    volumeLabel = drive.VolumeLabel,
                    totalBytes = drive.TotalBytes,
                    freeBytes = drive.FreeBytes,
                    usedBytes = Math.Max(0, drive.TotalBytes - drive.FreeBytes),
                    freePercent = drive.TotalBytes > 0 ? Math.Round(drive.FreeBytes * 100.0 / drive.TotalBytes, 2) : 0.0,
                }
                : new { unavailable = "system drive telemetry could not be measured" },
            memory = memory.MeasurementSucceeded && memory.TotalPhysicalBytes > 0
                ? (object)new
                {
                    totalBytes = memory.TotalPhysicalBytes,
                    availableBytes = memory.AvailablePhysicalBytes,
                    usedBytes = memory.UsedPhysicalBytes,
                    usedPercent = Math.Round(memory.UsedPercent, 2),
                    systemCacheBytes = memory.SystemCacheBytes,
                }
                : new { unavailable = "memory telemetry could not be measured" },
            volume = volume,
            history = new
            {
                rootPath = DiagnosticRedactor.RedactPath(root),
                snapshotCount = snapshots.Count,
                latestUtc = snapshots.Count > 0 ? snapshots[^1].CreatedUtc.ToString("o") : null,
                forecast = forecast.HasForecast
                    ? (object)new
                    {
                        bytesPerDay = Math.Round(forecast.BytesPerDay),
                        projectedExhaustionUtc = forecast.ProjectedExhaustionUtc?.ToString("o"),
                        topCulprits = forecast.TopCulprits.Select(c => new
                        {
                            name = c.Name,
                            growthBytes = c.GrowthBytes,
                        }).ToList(),
                    }
                    : new { unavailable = forecast.Reason },
            },
            folderBudgets = budgets,
            duplicates,
            steam,
            recentIncidents = DiagnosticIncidentService.ListIncidentIds().Take(10).ToList(),
        };
    }

    private static async Task<object> BuildDuplicatesSummaryAsync(
        string root,
        long minBytes,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await DuplicateFileService.FindDuplicatesAsync(
                new[] { root }, minBytes, progress: null, ct: cancellationToken).ConfigureAwait(false);
            return new
            {
                duplicateGroups = result.Groups.Count,
                redundantFiles = result.TotalDuplicateFilesCount,
                wastedBytes = result.TotalWastedBytes,
                filesScanned = result.TotalScannedFiles,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (ex is OperationCanceledException)
            {
                throw;
            }

            return new { unavailable = $"duplicate scan failed: {ex.Message}" };
        }
    }

    private static async Task<object> BuildSteamSummaryAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await SteamLibraryService.ScanSteamAsync(steamRootOverride: null, measure: true, cancellationToken).ConfigureAwait(false);
            long totalShader = result.Games.Sum(g => g.ShaderCacheBytes ?? 0);
            return new
            {
                found = result.SteamRoot != null,
                libraries = result.LibraryPaths.Count,
                games = result.Games.Count,
                shaderCacheBytes = totalShader,
                notes = result.Notes,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (ex is OperationCanceledException)
            {
                throw;
            }

            return new { unavailable = $"steam scan failed: {ex.Message}" };
        }
    }

    private static string ResolveVersion()
    {
        try
        {
            return typeof(HealthReportService).Assembly.GetName().Version?.ToString(3) ?? "unknown";
        }
        catch
        {
            return "unknown";
        }
    }

    private static bool IsElevated()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
