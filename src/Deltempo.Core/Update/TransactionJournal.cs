using System.IO;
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

    public void Save()
    {
        UpdatedAtUtc = DateTime.UtcNow;
        string dir = GetDirectoryPath();
        Directory.CreateDirectory(dir);
        string json = JsonSerializer.Serialize(this, JsonOptions);
        string path = GetJournalPath();

        // Retry with backoff to handle concurrent access from multiple processes
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
                using var writer = new StreamWriter(fs);
                writer.Write(json);
                return;
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(50 * (attempt + 1));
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
