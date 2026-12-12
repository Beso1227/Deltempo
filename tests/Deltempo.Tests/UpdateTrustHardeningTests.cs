using System;
using System.IO;
using System.Security.Cryptography;
using WinTempCleaner.Core.Update;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Regression tests for the run-1 update-trust fixes: Authenticode must bind to the
/// file bytes (WinVerifyTrust), and a transaction journal must belong to the
/// directory/txId it was loaded under.
/// </summary>
public class UpdateTrustHardeningTests : IDisposable
{
    private readonly string _dir;

    public UpdateTrustHardeningTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "Deltempo_Trust_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public void TryVerifyAuthenticode_SignedSystemBinary_ReturnsTrueWithPublisher()
    {
        string signed = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "kernel32.dll");
        Assert.True(File.Exists(signed), "Test host must have kernel32.dll.");

        bool ok = PatchIntegrityVerifier.TryVerifyAuthenticode(signed, out string publisher);

        Assert.True(ok, "A Microsoft-signed system binary must verify.");
        Assert.Contains("Microsoft", publisher, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryVerifyAuthenticode_TamperedCopy_ReturnsFalse()
    {
        string source = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "kernel32.dll");
        byte[] bytes = File.ReadAllBytes(source);
        bytes[bytes.Length / 2] ^= 0xFF;

        string tampered = Path.Combine(_dir, "tampered.dll");
        File.WriteAllBytes(tampered, bytes);

        Assert.False(PatchIntegrityVerifier.TryVerifyAuthenticode(tampered, out _));
    }

    [Fact]
    public void TryVerifyAuthenticode_SignedBinary_ReportsSignerThumbprint()
    {
        string signed = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "kernel32.dll");

        bool ok = PatchIntegrityVerifier.TryVerifyAuthenticode(signed, out string publisher, out string thumbprint);

        Assert.True(ok);
        Assert.Contains("Microsoft", publisher, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(40, thumbprint.Replace(" ", string.Empty).Length);
        Assert.True(thumbprint.All(c => Uri.IsHexDigit(c) || c == ' '), thumbprint);
    }

    [Theory]
    [InlineData("ABCDEF0123456789ABCDEF0123456789ABCDEF01", "abcdef0123456789abcdef0123456789abcdef01", true)] // DevSkim: ignore DS173237
    [InlineData("ABCDEF0123456789ABCDEF0123456789ABCDEF01", "ABCDEF0123456789ABCDEF0123456789ABCDEF02", false)]
    [InlineData("AB:CD:EF", "abcdef", true)]
    [InlineData("AB CD EF", "abcdef", true)]
    [InlineData("", "abcdef0123456789abcdef0123456789abcdef01", false)] // DevSkim: ignore DS173237
    [InlineData("abcdef0123456789abcdef0123456789abcdef01", "", true)] // DevSkim: ignore DS173237
    [InlineData("abcdef0123456789abcdef0123456789abcdef01", null, true)] // DevSkim: ignore DS173237
    [InlineData(null, "abcdef0123456789abcdef0123456789abcdef01", false)] // DevSkim: ignore DS173237
    public void PublisherThumbprintMatches_Matrix(string? actual, string? pinned, bool expected)
    {
        Assert.Equal(expected, UpdateService.PublisherThumbprintMatches(actual, pinned));
    }

    [Fact]
    public void PinnedPublisherThumbprint_IsConfigured()
    {
        // Guards against the pin being accidentally cleared: release signing is
        // configured (SIGNING_CERTIFICATE_PFX secret), so the pin must stay set.
        // Rotation procedure lives on the constant in UpdateService.
        Assert.Equal(40, UpdateService.PinnedPublisherThumbprint.Length);
        Assert.True(UpdateService.PinnedPublisherThumbprint.All(Uri.IsHexDigit));
    }

    [Fact]
    public void TryVerifyAuthenticode_UnsignedFile_ReturnsFalse()
    {
        string unsigned = Path.Combine(_dir, "unsigned.bin");
        File.WriteAllBytes(unsigned, new byte[4096]);

        Assert.False(PatchIntegrityVerifier.TryVerifyAuthenticode(unsigned, out string publisher));
        Assert.Equal(string.Empty, publisher);
    }

    [Fact]
    public void JournalLoad_TraversalTransactionId_ReturnsNull()
    {
        Assert.Null(TransactionJournal.Load("../evil", _dir));
        Assert.Null(TransactionJournal.Load(@"..\evil", _dir));
        Assert.Null(TransactionJournal.Load("a/b", _dir));
    }

    [Fact]
    public void JournalLoad_MismatchedTransactionId_ReturnsNull()
    {
        string ownId = Guid.NewGuid().ToString("N");
        string otherId = Guid.NewGuid().ToString("N");

        var journal = new TransactionJournal
        {
            TransactionId = otherId,
            StorageRoot = _dir,
            Channel = "test",
            Version = "1.0.0"
        };
        journal.Save();

        string src = Path.Combine(_dir, otherId, "transaction.json");
        string dstDir = Path.Combine(_dir, ownId);
        Directory.CreateDirectory(dstDir);
        File.Copy(src, Path.Combine(dstDir, "transaction.json"));

        Assert.Null(TransactionJournal.Load(ownId, _dir));
        Assert.NotNull(TransactionJournal.Load(otherId, _dir));
    }

    // --- Rollback backup verification (recovery pre-move checks) ---

    private static byte[] CreateFakePe()
    {
        byte[] bytes = new byte[2048];
        bytes[0] = 0x4D; // 'M'
        bytes[1] = 0x5A; // 'Z'
        BitConverter.GetBytes(0x80).CopyTo(bytes, 0x3C); // e_lfanew
        bytes[0x80] = 0x50; // 'P'
        bytes[0x81] = 0x45; // 'E'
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
    public void VerifyBackupForRollback_ValidBackupInsideTransactionDir_ReturnsTrue()
    {
        string backupPath = Path.Combine(_dir, "pending.exe");
        File.WriteAllBytes(backupPath, CreateFakePe());
        string hash = Sha256HexOfFile(backupPath);

        var (journal, txDir) = SetupJournal(hash);
        string realBackupPath = Path.Combine(txDir, "backup.exe");
        File.Copy(backupPath, realBackupPath);

        Assert.True(UpdateRecoveryHelper.VerifyBackupForRollback(journal, realBackupPath, out string reason),
            $"Valid backup must pass verification (reason: {reason}).");
    }

    [Fact]
    public void VerifyBackupForRollback_HashMismatch_ReturnsFalse()
    {
        var (journal, txDir) = SetupJournal(new string('0', 64));
        string backupPath = Path.Combine(txDir, "backup.exe");
        File.WriteAllBytes(backupPath, CreateFakePe());

        Assert.False(UpdateRecoveryHelper.VerifyBackupForRollback(journal, backupPath, out string reason));
        Assert.Contains("SHA-256", reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void VerifyBackupForRollback_BackupOutsideTransactionDir_ReturnsFalse()
    {
        string outsidePath = Path.Combine(_dir, "outside.exe");
        File.WriteAllBytes(outsidePath, CreateFakePe());
        string hash = Sha256HexOfFile(outsidePath);

        var (journal, _) = SetupJournal(hash);

        Assert.False(UpdateRecoveryHelper.VerifyBackupForRollback(journal, outsidePath, out string reason));
        Assert.Contains("outside", reason, StringComparison.OrdinalIgnoreCase);
    }
}
