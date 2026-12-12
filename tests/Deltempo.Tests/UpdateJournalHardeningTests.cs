using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using WinTempCleaner.Core.Update;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins the journal-trust hardening: rollback requires a recorded digest (empty
/// digest previously skipped the hash check), recovery's commit transitions exist,
/// oversize journals are refused without being slurped, and atomic saves leave no
/// temp litter behind.
/// </summary>
public class UpdateJournalHardeningTests : IDisposable
{
    private readonly string _dir;

    public UpdateJournalHardeningTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "deltempo-journal-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static byte[] CreateFakePe()
    {
        byte[] bytes = new byte[2048];
        bytes[0] = 0x4D;
        bytes[1] = 0x5A;
        BitConverter.GetBytes(0x80).CopyTo(bytes, 0x3C);
        bytes[0x80] = 0x50;
        bytes[0x81] = 0x45;
        return bytes;
    }

    private static string Sha256HexOfFile(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private (TransactionJournal Journal, string TxDir) SetupJournal(string backupSha256)
    {
        string txId = Guid.NewGuid().ToString("N");
        string txDir = Path.Combine(_dir, txId);
        Directory.CreateDirectory(txDir);
        var journal = new TransactionJournal
        {
            TransactionId = txId,
            StorageRoot = _dir,
            Channel = "test",
            Version = "1.0.0",
            BackupSha256 = backupSha256
        };
        return (journal, txDir);
    }

    [Fact]
    public void VerifyBackupForRollback_EmptyDigest_ReturnsFalse()
    {
        var (journal, txDir) = SetupJournal(backupSha256: string.Empty);
        string backupPath = Path.Combine(txDir, "backup.exe");
        File.WriteAllBytes(backupPath, CreateFakePe());

        Assert.False(UpdateRecoveryHelper.VerifyBackupForRollback(journal, backupPath, out string reason));
        Assert.Contains("digest", reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NextState_RecoveryCommitEdgesExist()
    {
        Assert.NotNull(TransactionJournal.NextState(TransactionState.Installed, TransactionState.Committed));
        Assert.NotNull(TransactionJournal.NextState(TransactionState.Launched, TransactionState.Committed));
        Assert.NotNull(TransactionJournal.NextState(TransactionState.HealthCheckPassed, TransactionState.Committed));
    }

    [Fact]
    public void Load_OversizeJournal_ReturnsNull()
    {
        string txId = Guid.NewGuid().ToString("N");
        string txDir = Path.Combine(_dir, txId);
        Directory.CreateDirectory(txDir);
        File.WriteAllBytes(
            Path.Combine(txDir, "transaction.json"),
            new byte[2 * 1024 * 1024]);

        Assert.Null(TransactionJournal.Load(txId, _dir));
    }

    [Fact]
    public void Save_LeavesNoTempFilesAndRoundTrips()
    {
        var (journal, txDir) = SetupJournal(Sha256HexOfFile(AssemblyFileProbe()));

        journal.Save();

        Assert.Empty(Directory.EnumerateFiles(txDir, "transaction.json.tmp-*"));
        var loaded = TransactionJournal.Load(journal.TransactionId, _dir);
        Assert.NotNull(loaded);
        Assert.Equal(journal.TransactionId, loaded!.TransactionId);
    }

    private static string AssemblyFileProbe()
    {
        string probe = Path.Combine(Path.GetTempPath(), "deltempo-journal-probe-" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(probe, CreateFakePe());
        return probe;
    }

    [Fact]
    public void SaveLoad_SignedJournalVerifiesAndTamperedJournalIsRejected()
    {
        var (journal, txDir) = SetupJournal(Sha256HexOfFile(AssemblyFileProbe()));
        journal.TargetPath = @"C:\Apps\Deltempo.exe";
        journal.Save();

        string journalPath = Path.Combine(txDir, "transaction.json");
        Assert.NotNull(TransactionJournal.Load(journal.TransactionId, _dir));

        // Tamper with the signed payload: verification must refuse the record.
        string original = File.ReadAllText(journalPath);
        string tampered = original.Replace("C:\\\\Apps\\\\Deltempo.exe", "C:\\\\Apps\\\\evil.exe", StringComparison.Ordinal);
        Assert.NotEqual(original, tampered);
        File.WriteAllText(journalPath, tampered);
        Assert.Null(TransactionJournal.Load(journal.TransactionId, _dir));
    }

    [Fact]
    public void Load_UnsignedJournalRejectedWhenKeyExists()
    {
        var (journal, txDir) = SetupJournal(Sha256HexOfFile(AssemblyFileProbe()));
        journal.Save(); // establishes the store key

        // Strip the signature: an unsigned record in a keyed store is a forgery.
        string journalPath = Path.Combine(txDir, "transaction.json");
        var stripped = JsonSerializer.Deserialize<TransactionJournal>(File.ReadAllText(journalPath))!;
        stripped.IntegrityHmac = string.Empty;
        File.WriteAllText(journalPath, JsonSerializer.Serialize(stripped));

        Assert.Null(TransactionJournal.Load(journal.TransactionId, _dir));
    }

    [Fact]
    public void Load_WrongStoreKeyRejected()
    {
        var (journal, _) = SetupJournal(Sha256HexOfFile(AssemblyFileProbe()));
        journal.Save();

        // Replace the store key (the restricted ACL refuses a plain overwrite even
        // from the owner - delete + recreate): signatures under the old key fail.
        string keyPath = Path.Combine(_dir, ".journal-key");
        File.Delete(keyPath);
        File.WriteAllBytes(keyPath, new byte[32]);

        Assert.Null(TransactionJournal.Load(journal.TransactionId, _dir));
    }

    [Fact]
    public void HealthEventName_IncludesNonceWhenPresent()
    {
        string withNonce = TransactionJournal.HealthEventName("abc123", "nonce42");
        Assert.Contains("nonce42", withNonce, StringComparison.Ordinal);
        Assert.Contains("abc123", withNonce, StringComparison.Ordinal);

        string legacy = TransactionJournal.HealthEventName("abc123", string.Empty);
        Assert.DoesNotContain("nonce", legacy, StringComparison.OrdinalIgnoreCase);
    }
}
