using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace WinTempCleaner.Services;

/// <summary>
/// `deltempo vault` — the user surface for the Undo Vault: list protected runs,
/// restore one byte-for-byte (never overwriting anything that exists now), or
/// prune expired/over-cap runs. Restore needs no confirmation code because the
/// engine refuses to overwrite: every outcome is either a verified restore into
/// a vacant path or an explicit skip/failure.
/// </summary>
public static partial class CliRunner
{
    private static async Task<int> HandleVaultAsync(string[] args)
    {
        bool isJson = HasFlag(args, "--json", "-j");
        string? vaultDir = GetOptionValue(args, "--vault") ?? UndoVaultService.GetDefaultVaultDirectory();
        string sub = args.Length > 1 && !args[1].StartsWith("-", StringComparison.Ordinal)
            ? args[1].ToLowerInvariant()
            : "list";

        try
        {
            return sub switch
            {
                "restore" => await RestoreVaultRunAsync(args, vaultDir, isJson),
                "prune" => PruneVault(vaultDir, isJson),
                "list" => ListVaultRuns(vaultDir, isJson),
                _ => UnknownVaultVerb(sub, isJson),
            };
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = ex.Message, errorCode = "VAULT-FAILED" }));
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  [X] Vault command failed: {ex.Message}");
                Console.ResetColor();
            }

            return 1;
        }
    }

    private static int ListVaultRuns(string vaultDir, bool isJson)
    {
        var runs = UndoVaultService.LoadRuns(vaultDir);
        long totalBytes = runs.Sum(r => r.Entries.Sum(e => e.SizeBytes));

        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                vaultDirectory = vaultDir,
                count = runs.Count,
                totalBytes,
                runs = runs.Select(r => new
                {
                    runId = r.RunId,
                    createdUtc = r.CreatedUtc.ToString("o"),
                    files = r.Entries.Count,
                    bytes = r.Entries.Sum(e => e.SizeBytes),
                }).ToList(),
            }));
            return 0;
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("  [Deltempo] Undo Vault runs (newest first):");
        Console.ResetColor();
        if (runs.Count == 0)
        {
            Console.WriteLine("    No protected runs yet. Runs appear here after a protected recycle (Disk Map → Protect copies first).");
            Console.WriteLine($"    Folder: {vaultDir}");
            return 0;
        }

        foreach (var run in runs)
        {
            long bytes = run.Entries.Sum(e => e.SizeBytes);
            Console.WriteLine($"    {run.RunId}  {run.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}  {run.Entries.Count} file(s), {Models.TargetFolderInfo.FormatBytes(bytes)}");
        }

        Console.WriteLine($"  Total: {Models.TargetFolderInfo.FormatBytes(totalBytes)} protected. Restore one with: deltempo vault restore <runId>");
        return 0;
    }

    private static async Task<int> RestoreVaultRunAsync(string[] args, string vaultDir, bool isJson)
    {
        string? runId = args.Length > 2 && !args[2].StartsWith("-", StringComparison.Ordinal)
            ? args[2]
            : GetOptionValue(args, "--run");
        if (string.IsNullOrWhiteSpace(runId))
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = "missing run id", errorCode = "BAD-ARGUMENT" }));
            }
            else
            {
                Console.WriteLine("  Usage: deltempo vault restore <runId>");
            }

            return 1;
        }

        var run = UndoVaultService.LoadRuns(vaultDir)
            .FirstOrDefault(r => string.Equals(r.RunId, runId, StringComparison.OrdinalIgnoreCase));
        if (run == null)
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = $"no vault run '{runId}'", errorCode = "NOT-FOUND" }));
            }
            else
            {
                Console.WriteLine($"  No vault run '{runId}'. List runs with: deltempo vault list");
            }

            return 1;
        }

        var result = await UndoVaultService.RestoreRunAsync(run, vaultDir);

        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                runId = run.RunId,
                restored = result.RestoredCount,
                skippedExisting = result.SkippedExistingCount,
                failed = result.FailedCount,
                items = result.Items.Select(i => new
                {
                    originalPath = i.OriginalPath,
                    status = i.Status.ToString(),
                    detail = i.Detail,
                }).ToList(),
            }));
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"  [Deltempo] Restoring vault run {run.RunId}:");
            Console.ResetColor();
            foreach (var item in result.Items)
            {
                string mark = item.Status == UndoVaultRestoreStatus.Restored ? "[OK]" : "[--]";
                Console.WriteLine($"    {mark} {item.OriginalPath} - {item.Detail}");
            }

            Console.WriteLine($"  Restored {result.RestoredCount}, skipped {result.SkippedExistingCount} (already exists), failed {result.FailedCount}.");
        }

        return result.FailedCount == 0 ? 0 : 1;
    }

    private static int PruneVault(string vaultDir, bool isJson)
    {
        int retentionDays = 30;
        try { retentionDays = SettingsService.Current.UndoVaultRetentionDays; } catch { }
        var (freed, deleted) = UndoVaultService.PruneExpired(vaultDir, retentionDays, configuredMaxBytes: 0);

        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { freedBytes = freed, deletedRuns = deleted, retentionDays }));
        }
        else
        {
            Console.WriteLine($"  Pruned {deleted} run(s), freed {Models.TargetFolderInfo.FormatBytes(freed)} (retention: {retentionDays} day(s) + size cap).");
        }

        return 0;
    }

    private static int UnknownVaultVerb(string sub, bool isJson)
    {
        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { error = $"unknown vault verb: {sub}", errorCode = "BAD-ARGUMENT" }));
        }
        else
        {
            Console.WriteLine($"  Unknown vault verb '{sub}'. Use: list | restore <runId> | prune");
        }

        return 1;
    }
}
