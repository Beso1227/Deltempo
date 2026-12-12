using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinTempCleaner.Core.Update;

/// <summary>
/// Transaction states for the update lifecycle.
/// Enforces strict state transitions; any invalid transition is rejected.
/// </summary>
public enum TransactionState
{
    Discovered,
    Downloaded,
    DownloadVerified,
    Staged,
    StageVerified,
    BackupCreated,
    InstallStarted,
    Installed,
    Launched,
    HealthCheckPassed,
    Committed,
    RolledBack,
    Failed
}

/// <summary>
/// Persistent JSON journal for crash/power-loss recovery.
/// Saved at %ProgramData%\Deltempo\Updates\{txId}\transaction.json
/// </summary>
public class TransactionJournal
{
    private static readonly JsonSerializerOptions JsonOptions = UpdateJsonContext.Default.Options;

    [JsonPropertyName("transactionId")]
    public string TransactionId { get; set; } = string.Empty;

    /// <summary>
    /// Optional root directory for transaction journals. Production uses the
    /// machine-wide update store; callers such as tests can supply an isolated
    /// directory without changing process-wide environment state.
    /// </summary>
    [JsonIgnore]
    public string? StorageRoot { get; set; }

    [JsonPropertyName("state")]
    public TransactionState State { get; set; } = TransactionState.Discovered;

    [JsonPropertyName("createdAtUtc")]
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [JsonPropertyName("updatedAtUtc")]
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    [JsonPropertyName("channel")]
    public string Channel { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("commitSha")]
    public string CommitSha { get; set; } = string.Empty;

    [JsonPropertyName("stagedPath")]
    public string StagedPath { get; set; } = string.Empty;

    [JsonPropertyName("targetPath")]
    public string TargetPath { get; set; } = string.Empty;

    [JsonPropertyName("backupPath")]
    public string BackupPath { get; set; } = string.Empty;

    [JsonPropertyName("expectedSha256")]
    public string ExpectedSha256 { get; set; } = string.Empty;

    /// <summary>
    /// SHA-256 of the previous executable recorded when the backup copy is
    /// made. Rollback paths verify the backup bytes against this digest
    /// before restoring them over the target. Empty on legacy journals
    /// written before this field existed.
    /// </summary>
    [JsonPropertyName("backupSha256")]
    public string BackupSha256 { get; set; } = string.Empty;

    /// <summary>
    /// Per-transaction secret echoed by the launched binary in its
    /// health.signal file ("OK:{nonce}:..."). The coordinator only accepts a
    /// signal carrying this nonce, so a planted health.signal written without
    /// reading the journal cannot force a commit. Empty on legacy journals.
    /// </summary>
    [JsonPropertyName("healthNonce")]
    public string HealthNonce { get; set; } = string.Empty;

    [JsonPropertyName("expectedSizeBytes")]
    public long ExpectedSizeBytes { get; set; }

    [JsonPropertyName("callerPid")]
    public int CallerPid { get; set; }

    [JsonPropertyName("errorMessage")]
    public string ErrorMessage { get; set; } = string.Empty;

    /// <summary>
    /// HMAC-SHA256 (lowercase hex) over the canonical serialization with this field
    /// empty, keyed by the update store's signing key (.journal-key). The journal is
    /// an instruction set consumed by elevated recovery/coordinator code; the digest
    /// and containment checks elsewhere prove self-consistency, this proves the
    /// record was written by elevated Deltempo code holding the store key.
    /// Empty on legacy journals written before signing existed - Load rejects those
    /// once a store key exists.
    /// </summary>
    [JsonPropertyName("integrityHmac")]
    public string IntegrityHmac { get; set; } = string.Empty;

    /// <summary>
    /// Valid state transitions. Returns the new state if valid, or null if invalid.
    /// </summary>
    public static TransactionState? NextState(TransactionState current, TransactionState desired)
    {
        if (current == desired)
            return desired;

        return current switch
        {
            TransactionState.Discovered when desired == TransactionState.Downloaded => desired,
            TransactionState.Downloaded when desired == TransactionState.DownloadVerified => desired,
            TransactionState.DownloadVerified when desired == TransactionState.Staged => desired,
            TransactionState.Staged when desired == TransactionState.StageVerified => desired,
            TransactionState.StageVerified when desired == TransactionState.BackupCreated => desired,
            TransactionState.BackupCreated when desired == TransactionState.InstallStarted => desired,
            TransactionState.InstallStarted when desired == TransactionState.Installed => desired,
            TransactionState.Installed when desired == TransactionState.Launched => desired,
            TransactionState.Launched when desired == TransactionState.HealthCheckPassed => desired,
            TransactionState.HealthCheckPassed when desired == TransactionState.Committed => desired,
            // Startup recovery verifies the installed binary and commits directly from
            // Installed/Launched/HealthCheckPassed. (These edges were missing: recovery
            // threw, the transaction stayed "incomplete" forever, and re-ran every launch.)
            TransactionState.Installed when desired == TransactionState.Committed => desired,
            TransactionState.Launched when desired == TransactionState.Committed => desired,
            // Rollback can be initiated from all active pre-terminal states
            TransactionState.Discovered when desired == TransactionState.RolledBack => desired,
            TransactionState.Downloaded when desired == TransactionState.RolledBack => desired,
            TransactionState.DownloadVerified when desired == TransactionState.RolledBack => desired,
            TransactionState.Staged when desired == TransactionState.RolledBack => desired,
            TransactionState.StageVerified when desired == TransactionState.RolledBack => desired,
            TransactionState.BackupCreated when desired == TransactionState.RolledBack => desired,
            TransactionState.InstallStarted when desired == TransactionState.RolledBack => desired,
            TransactionState.Installed when desired == TransactionState.RolledBack => desired,
            TransactionState.Launched when desired == TransactionState.RolledBack => desired,
            TransactionState.HealthCheckPassed when desired == TransactionState.RolledBack => desired,
            // Failure can be set from any state (including rollback failure)
            _ when desired == TransactionState.Failed => desired,
            _ => null
        };
    }

    public string GetDirectoryPath()
    {
        return Path.Combine(GetStorageRoot(), TransactionId);
    }

    public string GetJournalPath()
    {
        return Path.Combine(GetDirectoryPath(), "transaction.json");
    }

    public string GetHealthSignalPath()
    {
        return Path.Combine(GetDirectoryPath(), "health.signal");
    }

    /// <summary>
    /// The named health-handshake event for a transaction. The per-transaction nonce
    /// is part of the name: without it the name is predictable from the transaction id
    /// alone and any same-user process could pre-signal it to force a commit.
    /// </summary>
    public static string HealthEventName(string transactionId, string? healthNonce)
    {
        return string.IsNullOrWhiteSpace(healthNonce)
            ? $"Local\\Deltempo_Health_{transactionId}"
            : $"Local\\Deltempo_Health_{transactionId}_{healthNonce}";
    }

    /// <summary>
    /// HMAC over the canonical serialization with <see cref="IntegrityHmac"/> empty.
    /// Serialization is deterministic for this model (declaration order, source-gen
    /// context), so Load can recompute it from the deserialized record.
    /// </summary>
    private string ComputeIntegrityHmac(byte[] key)
    {
        string previous = IntegrityHmac;
        IntegrityHmac = string.Empty;
        string canonical = JsonSerializer.Serialize(this, JsonOptions);
        IntegrityHmac = previous;
        using var hmac = new HMACSHA256(key);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private static bool VerifyIntegrity(TransactionJournal journal, string storageRoot)
    {
        byte[]? key = GetOrCreateJournalKey(storageRoot);
        if (key == null)
        {
            // No key available (key file unreadable AND uncreatable): legacy/test
            // stores keep working unsigned. Elevated production always resolves a key.
            return true;
        }

        string stored = journal.IntegrityHmac ?? string.Empty;
        if (stored.Length == 0)
        {
            return false;
        }

        string expected = journal.ComputeIntegrityHmac(key);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(stored.ToLowerInvariant()));
    }

    private const string JournalKeyFileName = ".journal-key";
    private const int JournalKeyBytes = 32;

    /// <summary>
    /// Loads or creates the store signing key. A key file writable by a broad
    /// principal (Everyone/Users/Authenticated Users) is treated as planted:
    /// deleted and recreated, invalidating anything signed with it.
    /// Returns null when no key can be established (callers then go unsigned).
    /// </summary>
    private static byte[]? GetOrCreateJournalKey(string storageRoot)
    {
        try
        {
            Directory.CreateDirectory(storageRoot);
            string keyPath = Path.Combine(storageRoot, JournalKeyFileName);

            if (File.Exists(keyPath))
            {
                if (HasBroadWriteAccess(keyPath))
                {
                    try { File.Delete(keyPath); } catch { return null; }
                }
                else
                {
                    byte[] existing = File.ReadAllBytes(keyPath);
                    if (existing.Length == JournalKeyBytes)
                    {
                        return existing;
                    }

                    try { File.Delete(keyPath); } catch { return null; }
                }
            }

            byte[] key = RandomNumberGenerator.GetBytes(JournalKeyBytes);
            string temp = keyPath + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(temp, key);
            TryRestrictKeyAcl(temp);
            try
            {
                File.Move(temp, keyPath, overwrite: false);
            }
            catch (IOException) when (File.Exists(keyPath))
            {
                try { File.Delete(temp); } catch { }
                byte[] raced = File.ReadAllBytes(keyPath);
                return raced.Length == JournalKeyBytes ? raced : null;
            }

            return key;
        }
        catch
        {
            return null;
        }
    }

    private static bool HasBroadWriteAccess(string path)
    {
        try
        {
            var security = new FileInfo(path).GetAccessControl();
            var broadSids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "S-1-1-0",      // Everyone
                "S-1-5-32-545", // BUILTIN\Users
                "S-1-5-11",     // Authenticated Users
            };
            const FileSystemRights writeRights =
                FileSystemRights.Write | FileSystemRights.Modify | FileSystemRights.FullControl |
                FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories |
                FileSystemRights.Delete | FileSystemRights.ChangePermissions;

            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType == AccessControlType.Allow &&
                    broadSids.Contains(rule.IdentityReference.Value) &&
                    (rule.FileSystemRights & writeRights) != 0)
                {
                    return true;
                }
            }

            return false;
        }
        catch
        {
            return true;
        }
    }

    private static void TryRestrictKeyAcl(string path)
    {
        try
        {
            var security = new FileInfo(path).GetAccessControl();
            security.SetAccessRuleProtection(true, false);
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                security.RemoveAccessRule(rule);
            }

            security.AddAccessRule(new FileSystemAccessRule(
                "BUILTIN\\Administrators", FileSystemRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(
                "SYSTEM", FileSystemRights.FullControl, AccessControlType.Allow));

            // Unelevated creators (tests, temp stores) must still read their own key;
            // elevated production runs are covered by Administrators above.
            if (!WinTempCleaner.Services.ElevationService.IsRunAsAdmin())
            {
                string? user = WindowsIdentity.GetCurrent()?.Name;
                if (!string.IsNullOrEmpty(user))
                {
                    security.AddAccessRule(new FileSystemAccessRule(
                        user, FileSystemRights.Read, AccessControlType.Allow));
                }
            }

            new FileInfo(path).SetAccessControl(security);
        }
        catch
        {
            // Best effort: the broad-write check at load still gates planted keys.
        }
    }

    public void Save()
    {
        UpdatedAtUtc = DateTime.UtcNow;
        string dir = GetDirectoryPath();
        Directory.CreateDirectory(dir);

        byte[]? signingKey = GetOrCreateJournalKey(GetStorageRoot());
        if (signingKey != null)
        {
            IntegrityHmac = ComputeIntegrityHmac(signingKey);
        }

        string json = JsonSerializer.Serialize(this, JsonOptions);
        string path = GetJournalPath();

        // Atomic replace (temp file + move): truncating the live journal in place meant
        // a crash/power loss mid-save corrupted it, Load returned null, and a
        // half-installed update was stranded with no recovery record at all.
        string tempPath = path + ".tmp-" + Guid.NewGuid().ToString("N");

        // Retry with backoff to handle concurrent access from multiple processes
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, path, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(50 * (attempt + 1));
            }
            catch
            {
                try { File.Delete(tempPath); } catch { }
                throw;
            }
        }
    }

    public static TransactionJournal? Load(string transactionId, string? storageRoot = null)
    {
        // The txId becomes a path segment below the store root. Reject anything that
        // is not a plain directory name so a crafted argument cannot traverse out
        // of the Updates store (legitimate ids are Guid "N" values).
        if (string.IsNullOrWhiteSpace(transactionId) ||
            transactionId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            !string.Equals(Path.GetFileName(transactionId), transactionId, StringComparison.Ordinal))
        {
            return null;
        }

        string baseDir = GetStorageRoot(storageRoot);
        string journalPath = Path.Combine(baseDir, transactionId, "transaction.json");

        if (!File.Exists(journalPath))
            return null;

        // A legitimate journal is ~1 KB. Refuse to slurp a planted multi-GB file into
        // memory at every startup enumeration.
        if (new FileInfo(journalPath).Length > 1024 * 1024)
            return null;

        for (int attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                using var fs = new FileStream(journalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(fs);
                string json = reader.ReadToEnd();
                TransactionJournal? journal = JsonSerializer.Deserialize<TransactionJournal>(json, JsonOptions);
                if (journal != null &&
                    !string.Equals(journal.TransactionId, transactionId, StringComparison.OrdinalIgnoreCase))
                {
                    // The journal body must belong to the directory it was loaded
                    // from; a mismatched identity means planted or corrupted state.
                    return null;
                }
                if (journal != null && !VerifyIntegrity(journal, baseDir))
                {
                    // Self-consistent but unsigned/forged: elevated recovery and the
                    // coordinator must never execute instructions from a record the
                    // store key did not sign.
                    return null;
                }
                if (journal != null) journal.StorageRoot = baseDir;
                return journal;
            }
            catch (IOException) when (attempt < 3)
            {
                Thread.Sleep(50 * (attempt + 1));
            }
            catch
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>
    /// Scans for incomplete transactions (from crash/reboot) and returns them.
    /// </summary>
    public static List<TransactionJournal> FindIncompleteTransactions(string? storageRoot = null)
    {
        var result = new List<TransactionJournal>();
        string baseDir = GetStorageRoot(storageRoot);

        if (!Directory.Exists(baseDir))
            return result;

        foreach (var dir in Directory.GetDirectories(baseDir))
        {
            string journalPath = Path.Combine(dir, "transaction.json");
            if (!File.Exists(journalPath))
                continue;

            var journal = Load(Path.GetFileName(dir), baseDir);
            if (journal != null && journal.State is not (TransactionState.Committed or TransactionState.RolledBack or TransactionState.Failed))
            {
                result.Add(journal);
            }
        }

        return result;
    }

    private string GetStorageRoot() => GetStorageRoot(StorageRoot);

    private static string GetStorageRoot(string? storageRoot)
    {
        return string.IsNullOrWhiteSpace(storageRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Deltempo", "Updates")
            : Path.GetFullPath(storageRoot);
    }

    public void TransitionTo(TransactionState newState, string? errorMessage = null)
    {
        var validNext = NextState(State, newState);
        if (validNext == null)
        {
            throw new InvalidOperationException($"Invalid state transition: {State} -> {newState}");
        }

        State = validNext.Value;
        if (errorMessage != null)
            ErrorMessage = errorMessage;

        Save();
    }
}
