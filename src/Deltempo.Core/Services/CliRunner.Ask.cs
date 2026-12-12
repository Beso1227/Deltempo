using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

/// <summary>
/// `deltempo ask "..."` — plain-words requests, translated locally
/// and deterministically. The translation is always shown before
/// anything runs. Cleanup intent ("clean/delete/remove ...")
/// produces an AgentPlanService plan with a confirmation code —
/// ask never deletes anything itself.
/// </summary>
public static partial class CliRunner
{
    private static async Task<int> HandleAskAsync(string[] args)
    {
        bool isJson = HasFlag(args, "--json", "-j");
        string? rootArg = GetOptionValue(args, "--root", "--path");

        string question = string.Join(" ", args.Skip(1)
            .Where(a => !a.StartsWith("-", StringComparison.Ordinal) && !IsOptionValue(args, a))
            .Select(a => a.Trim('"', '\'')));
        if (string.IsNullOrWhiteSpace(question))
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = "missing question", errorCode = "BAD-ARGUMENT" }));
            }
            else
            {
                Console.WriteLine("  Usage: deltempo ask \"find videos I haven't opened in a year larger than 1 GB\" [--music] [--root <path>] [--json]");
            }

            return 1;
        }

        var translation = DiskQueryService.TranslatePlainWords(question);
        bool wantsCleanup = IsCleanupIntent(question);
        string folder = string.IsNullOrWhiteSpace(rootArg)
            ? Directory.GetCurrentDirectory()
            : Path.GetFullPath(rootArg.Trim());

        if (!Directory.Exists(folder))
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = $"folder not found: {folder}", errorCode = "NOT-FOUND" }));
            }
            else
            {
                Console.WriteLine($"  Folder not found: {folder}");
            }

            return 1;
        }

        if (!isJson)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("  [Deltempo] Ask");
            Console.ResetColor();
            Console.WriteLine($"  You asked: {question}");
            Console.WriteLine("  I understood (query): " + (translation.Query.Length > 0 ? translation.Query : "(no filters matched)"));
            if (translation.IgnoredWords.Count > 0)
            {
                Console.WriteLine($"  Ignored words: {string.Join(", ", translation.IgnoredWords)}");
            }
            Console.WriteLine($"  Folder: {folder}");
            Console.WriteLine();
        }

        if (wantsCleanup)
        {
            return await AskCreateCleanupPlanAsync(folder, translation, isJson);
        }

        // Read-only path: scan the folder and apply the translated query.
        FolderScanSnapshot snapshot;
        try
        {
            snapshot = await FolderScanHistoryService.ScanFolderAsync(folder).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = ex.Message, errorCode = "SCAN-FAILED" }));
            }
            else
            {
                Console.WriteLine($"  Scan failed: {ex.Message}");
            }

            return 1;
        }

        var parsed = DiskQueryService.Parse(translation.Query);
        var hits = parsed.Apply(snapshot.Entries);
        long totalBytes = hits.Sum(h => h.SizeBytes);

        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                question,
                query = translation.Query,
                ignoredWords = translation.IgnoredWords,
                folder,
                scannedFiles = snapshot.FileCount,
                matchedFiles = hits.Count,
                matchedBytes = totalBytes,
                matches = hits.Take(100).Select(h => new
                {
                    relativePath = h.RelativePath,
                    sizeBytes = h.SizeBytes,
                    lastWriteUtc = h.LastWriteUtc.ToString("o"),
                }).ToList(),
            }));
            return 0;
        }

        Console.WriteLine($"  Matched {hits.Count} file(s), {TargetFolderInfo.FormatBytes(totalBytes)} total:");
        foreach (var hit in hits.Take(25))
        {
            Console.WriteLine($"    {TargetFolderInfo.FormatBytes(hit.SizeBytes),10}  {hit.RelativePath}");
        }
        if (hits.Count > 25)
        {
            Console.WriteLine($"    ... and {hits.Count - 25} more");
        }

        return 0;
    }

    private static async Task<int> AskCreateCleanupPlanAsync(string folder, DiskQueryTranslation translation, bool isJson)
    {
        // Cleanup intent goes through the plan/confirm protocol:
        // create (dry-run) the plan over the folder, and because
        // ask has no interactive confirmation channel here, the
        // plan is returned for the caller/agent to execute with
        // its code. Nothing is deleted by ask itself.
        //
        // The plan is scoped to the TRANSLATED QUERY: scan + apply the same filters
        // the read-only path uses, and pass the matched files as the plan's file set.
        // Previously the displayed query was decorative - the plan covered every
        // eligible file in the folder regardless of size/type/age filters.
        // An empty query (no filters understood) keeps the whole-folder behaviour.
        try
        {
            ICollection<string>? onlyPaths = null;
            if (!string.IsNullOrWhiteSpace(translation.Query))
            {
                FolderScanSnapshot snapshot;
                try
                {
                    snapshot = await FolderScanHistoryService.ScanFolderAsync(folder).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (isJson)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(new { error = ex.Message, errorCode = "SCAN-FAILED" }));
                    }
                    else
                    {
                        Console.WriteLine($"  Scan failed: {ex.Message}");
                    }

                    return 1;
                }

                var parsed = DiskQueryService.Parse(translation.Query);
                onlyPaths = parsed.Apply(snapshot.Entries)
                    .Select(e => Path.GetFullPath(Path.Combine(folder, e.RelativePath)))
                    .ToList();
            }

            var created = AgentPlanService.CreatePlan(
                scopeId: "ask-cleanup",
                scopeName: "Ask cleanup plan",
                directories: new[] { folder },
                source: "cli:ask",
                sendToRecycleBin: true,
                onlyFilePaths: onlyPaths);

            var eligibleActions = created.Record.Actions
                .Where(a => a.Action is WinTempCleaner.Core.Cleaning.IntendedCleanupAction.MoveToRecycleBin
                    or WinTempCleaner.Core.Cleaning.IntendedCleanupAction.DeletePermanently)
                .ToList();
            long eligibleBytes = eligibleActions.Sum(a => a.SizeBytes);
            int eligibleCount = eligibleActions.Count;
            var eligibleFiles = eligibleActions
                .Select(a => Path.GetRelativePath(folder, a.FilePath))
                .ToList();

            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    action = "plan_created",
                    planId = created.Record.PlanId,
                    confirmationCode = created.ConfirmationCode,
                    expiresUtc = created.Record.ExpiresUtc.ToString("o"),
                    eligibleFiles = eligibleCount,
                    eligibleBytes,
                    files = eligibleFiles.Take(100).ToList(),
                    query = translation.Query,
                    note = "Nothing was deleted. Execute with: deltempo via MCP execute_plan, or the GUI.",
                }));
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("  Cleanup request detected — I created a dry-run plan instead of deleting anything:");
                Console.ResetColor();
                Console.WriteLine($"    Plan:        {created.Record.PlanId}");
                Console.WriteLine($"    Code:        {created.ConfirmationCode}  (single-use, expires {created.Record.ExpiresUtc.ToLocalTime():HH:mm})");
                Console.WriteLine($"    Eligible:    {eligibleCount} file(s), {TargetFolderInfo.FormatBytes(eligibleBytes)}");
                Console.WriteLine($"    Query:       {translation.Query}");
                foreach (string rel in eligibleFiles.Take(25))
                {
                    Console.WriteLine($"      {rel}");
                }
                if (eligibleFiles.Count > 25)
                {
                    Console.WriteLine($"      ... and {eligibleFiles.Count - 25} more");
                }
                Console.WriteLine("  Nothing was deleted. Review the plan, then execute it from your agent (MCP execute_plan) or the GUI.");
            }

            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = ex.Message, errorCode = "PLAN-FAILED" }));
            }
            else
            {
                Console.WriteLine($"  Could not create cleanup plan: {ex.Message}");
            }

            return 1;
        }
    }

    private static bool IsCleanupIntent(string question)
    {
        string q = " " + question.ToLowerInvariant() + " ";
        string[] verbs = { " clean ", " delete ", " remove ", " purge ", " free up ", " free space " };
        return verbs.Any(v => q.Contains(v, StringComparison.Ordinal));
    }

    private static bool IsOptionValue(string[] args, string candidate)
    {
        // Skip values belonging to --root/--path so the question text
        // doesn't swallow the folder argument.
        for (int i = 0; i < args.Length - 1; i++)
        {
            if ((args[i] == "--root" || args[i] == "--path") && args[i + 1] == candidate)
            {
                return true;
            }
        }

        return false;
    }
}
