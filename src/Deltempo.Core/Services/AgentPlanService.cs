using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Core.Diagnostics;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

/// <summary>
/// On-disk agent operation record. The journal is the audit trail:
/// every planned/executed/cancelled agent action lands here with
/// sanitized parameters and its measured outcome.
/// </summary>
public sealed class AgentJournalEntry
{
    public string OperationId { get; set; } = string.Empty;
    public DateTimeOffset TimestampUtc { get; set; }
    public string Source { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? PlanId { get; set; }
    public string? ScopeId { get; set; }
    public long Bytes { get; set; }
    public int Files { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// A stored cleanup plan awaiting confirmation. Only the HASH of
/// the confirmation code is persisted; the plaintext code exists
/// only in the response that created the plan. Plans expire and
/// are single-use.
/// </summary>
public sealed class AgentPlanRecord
{
    public string PlanId { get; set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public string ConfirmationHashHex { get; set; } = string.Empty;
    public string ScopeId { get; set; } = string.Empty;
    public string ScopeName { get; set; } = string.Empty;
    public List<string> Roots { get; set; } = new();
    public List<PlannedFileAction> Actions { get; set; } = new();
    public bool Consumed { get; set; }
}

public sealed class AgentPlanCreated
{
    public required AgentPlanRecord Record { get; init; }
    public required string ConfirmationCode { get; init; }
}

public sealed class AgentPlanExecutionResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public string? ErrorCode { get; set; }
    public long FreedBytes { get; set; }
    public int FilesDeleted { get; set; }
    public int FilesFailed { get; set; }
}

/// <summary>
/// Plan/confirm protocol for agent-driven cleanup. Creating a plan
/// runs the deterministic planner and stores it short-lived with a
/// hashed, single-use confirmation code; executing revalidates the
/// code, expiry, and every path through the same safety engine
/// before the executor touches a file. Fail closed everywhere:
/// unknown plan, wrong code, expired, replayed, or empty roots all
/// refuse without deleting anything. Every step is journaled.
/// </summary>
public static class AgentPlanService
{
    public static readonly TimeSpan DefaultPlanLifetime = TimeSpan.FromMinutes(30);

    public static string GetDefaultPlansDirectory()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo", "agent", "plans");
    }

    public static string GetDefaultJournalPath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo", "agent", "journal.ndjson");
    }

    /// <summary>
    /// Builds a plan for the given directories using the shared
    /// planner (24h shield on, recycle-bin intent), stores it, and
    /// returns the plan plus its one-time confirmation code.
    /// </summary>
    public static AgentPlanCreated CreatePlan(
        string scopeId,
        string scopeName,
        IEnumerable<string> directories,
        string source,
        bool sendToRecycleBin = true,
        TimeSpan? lifetime = null,
        string? plansDirectory = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(directories);
        var roots = directories
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(d => Path.GetFullPath(d.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (roots.Count == 0)
        {
            throw new ArgumentException("At least one existing directory is required.", nameof(directories));
        }

        foreach (string root in roots)
        {
            if (!Directory.Exists(root))
            {
                throw new DirectoryNotFoundException($"Directory not found: {root}");
            }
        }

        var plan = CleanupPlanner.CreatePlan(
            scopeId: string.IsNullOrWhiteSpace(scopeId) ? "agent-plan" : scopeId,
            scopeName: string.IsNullOrWhiteSpace(scopeName) ? scopeId : scopeName,
            directories: roots,
            apply24HourShield: true,
            sendToRecycleBin: sendToRecycleBin,
            ct: cancellationToken);

        string code = GenerateConfirmationCode();
        var now = DateTimeOffset.UtcNow;
        var record = new AgentPlanRecord
        {
            PlanId = "PLAN-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
            CreatedUtc = now,
            ExpiresUtc = now + (lifetime ?? DefaultPlanLifetime),
            ConfirmationHashHex = HashCode(code),
            ScopeId = plan.ScopeId,
            ScopeName = plan.ScopeName,
            Roots = roots,
            Actions = plan.Actions,
        };

        SaveRecord(record, plansDirectory);
        Journal(new AgentJournalEntry
        {
            OperationId = Guid.NewGuid().ToString("N"),
            TimestampUtc = now,
            Source = SanitizeSource(source),
            Status = "planned",
            PlanId = record.PlanId,
            ScopeId = record.ScopeId,
            Bytes = plan.EligibleBytes,
            Files = plan.EligibleCount,
        });

        return new AgentPlanCreated { Record = record, ConfirmationCode = code };
    }

    /// <summary>
    /// Executes a stored plan after verifying the confirmation code,
    /// expiry, and single-use consumption. The executor revalidates
    /// every action against the safety engine and the plan roots;
    /// anything that changed since planning fails closed per-file.
    /// </summary>
    public static async Task<AgentPlanExecutionResult> ExecutePlanAsync(
        string planId,
        string confirmationCode,
        string source,
        string? plansDirectory = null,
        CancellationToken cancellationToken = default)
    {
        var refuse = (string code, string message) =>
        {
            Journal(new AgentJournalEntry
            {
                OperationId = Guid.NewGuid().ToString("N"),
                TimestampUtc = DateTimeOffset.UtcNow,
                Source = SanitizeSource(source),
                Status = "refused",
                PlanId = planId,
                Error = code,
            });
            return Task.FromResult(new AgentPlanExecutionResult { Success = false, ErrorCode = code, Error = message });
        };

        if (string.IsNullOrWhiteSpace(planId) || string.IsNullOrWhiteSpace(confirmationCode))
        {
            return await refuse("BAD-ARGUMENT", "Plan id and confirmation code are required.");
        }

        var record = LoadRecord(planId, plansDirectory);
        if (record == null)
        {
            return await refuse("PLAN-NOT-FOUND", "No such plan. Create a plan first.");
        }

        if (record.Consumed)
        {
            return await refuse("PLAN-CONSUMED", "This plan was already executed or cancelled.");
        }

        if (DateTimeOffset.UtcNow > record.ExpiresUtc)
        {
            MarkConsumed(record, plansDirectory);
            return await refuse("PLAN-EXPIRED", "This plan has expired. Create a fresh plan.");
        }

        string suppliedHash = HashCode(confirmationCode.Trim());
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(suppliedHash),
                Encoding.ASCII.GetBytes(record.ConfirmationHashHex)))
        {
            return await refuse("BAD-CONFIRMATION", "Confirmation code does not match this plan.");
        }

        // Single-use: consume BEFORE executing so a retry can never
        // replay the same plan, even if execution partially fails.
        MarkConsumed(record, plansDirectory);

        var plan = new CleanupPlan
        {
            ScopeId = record.ScopeId,
            ScopeName = record.ScopeName,
            Actions = record.Actions,
        };

        try
        {
            var transaction = await CleanupExecutor.ExecutePlanAsync(
                plan,
                record.Roots,
                logAction: null,
                progressReport: null,
                ct: cancellationToken).ConfigureAwait(false);

            int filesDone = transaction.DeletedCount + transaction.RecycledCount;
            long bytesDone = transaction.DeletedBytes + transaction.RecycledBytes;
            Journal(new AgentJournalEntry
            {
                OperationId = Guid.NewGuid().ToString("N"),
                TimestampUtc = DateTimeOffset.UtcNow,
                Source = SanitizeSource(source),
                Status = "executed",
                PlanId = record.PlanId,
                ScopeId = record.ScopeId,
                Bytes = bytesDone,
                Files = filesDone,
                Error = transaction.FailedCount > 0 ? $"{transaction.FailedCount} file(s) failed" : null,
            });

            return new AgentPlanExecutionResult
            {
                Success = transaction.FailedCount == 0,
                FreedBytes = bytesDone,
                FilesDeleted = filesDone,
                FilesFailed = transaction.FailedCount,
                Error = transaction.FailedCount > 0 ? "completed_with_errors" : null,
                ErrorCode = transaction.FailedCount > 0 ? "PARTIAL" : null,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Journal(new AgentJournalEntry
            {
                OperationId = Guid.NewGuid().ToString("N"),
                TimestampUtc = DateTimeOffset.UtcNow,
                Source = SanitizeSource(source),
                Status = "failed",
                PlanId = record.PlanId,
                ScopeId = record.ScopeId,
                Error = DiagnosticRedactor.Redact(ex.Message),
            });
            throw;
        }
    }

    public static List<AgentJournalEntry> ReadJournal(int maxEntries = 100, string? journalPath = null)
    {
        string path = journalPath ?? GetDefaultJournalPath();
        var entries = new List<AgentJournalEntry>();
        try
        {
            if (!File.Exists(path) || PathSecurity.HasReparsePointComponent(path))
            {
                return entries;
            }

            foreach (string line in File.ReadLines(path))
            {
                try
                {
                    var entry = JsonSerializer.Deserialize<AgentJournalEntry>(line);
                    if (entry != null)
                    {
                        entries.Add(entry);
                    }
                }
                catch (JsonException)
                {
                    // Skip corrupt journal lines; the journal is advisory.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return entries;
        }

        return entries.Skip(Math.Max(0, entries.Count - Math.Max(1, maxEntries))).ToList();
    }

    internal static string GenerateConfirmationCode()
    {
        // 8 chars from an unambiguous alphabet (no 0/O/1/I/L confusables
        // that humans misread when copying from a chat window).
        const string alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        Span<byte> bytes = stackalloc byte[8];
        RandomNumberGenerator.Fill(bytes);
        var chars = new char[8];
        for (int i = 0; i < chars.Length; i++)
        {
            chars[i] = alphabet[bytes[i] % alphabet.Length];
        }

        return new string(chars);
    }

    internal static string HashCode(string code)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("deltempo-agent-plan:" + code));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string RecordPath(string planId, string? plansDirectory)
    {
        string root = plansDirectory ?? GetDefaultPlansDirectory();
        string safe = Path.GetFileName(planId);
        return Path.Combine(root, safe + ".json");
    }

    private static AgentPlanRecord? LoadRecord(string planId, string? plansDirectory)
    {
        string path = RecordPath(planId, plansDirectory);
        try
        {
            if (!File.Exists(path) || PathSecurity.HasReparsePointComponent(path))
            {
                return null;
            }

            var record = JsonSerializer.Deserialize<AgentPlanRecord>(File.ReadAllText(path));
            return record != null && string.Equals(record.PlanId, planId, StringComparison.OrdinalIgnoreCase)
                ? record
                : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void SaveRecord(AgentPlanRecord record, string? plansDirectory)
    {
        string root = plansDirectory ?? GetDefaultPlansDirectory();
        if (PathSecurity.HasReparsePointComponent(root))
        {
            throw new IOException("Agent plans directory contains a reparse point; refusing to write.");
        }

        Directory.CreateDirectory(root);
        string path = RecordPath(record.PlanId, plansDirectory);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(record));
        File.Move(temp, path, overwrite: true);
    }

    private static void MarkConsumed(AgentPlanRecord record, string? plansDirectory)
    {
        record.Consumed = true;
        try
        {
            SaveRecord(record, plansDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: an unconsumed record is still guarded by
            // expiry checks on the next load.
        }
    }

    private static void Journal(AgentJournalEntry entry)
    {
        try
        {
            string path = GetDefaultJournalPath();
            if (PathSecurity.HasReparsePointComponent(path))
            {
                return;
            }

            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.AppendAllText(path, JsonSerializer.Serialize(entry) + Environment.NewLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Journaling must never break the operation it records.
        }
    }

    private static string SanitizeSource(string? source)
    {
        return string.IsNullOrWhiteSpace(source) ? "agent" : DiagnosticRedactor.Redact(source.Trim());
    }
}
