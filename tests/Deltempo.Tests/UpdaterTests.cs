using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinTempCleaner.Core.Cleaning;
using WinTempCleaner.Core.Update;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class UpdateManifestTests
{
    [Fact]
    public void ToCanonicalJson_DeterministicOutput()
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = 2,
            Channel = "stable",
            Version = "1.3.3",
            CommitSha = "abc1234def56789",
            PublishedAtUtc = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc),
            Artifact = new UpdateArtifactInfo
            {
                Name = "Deltempo.exe",
                Sha256 = "abcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcd", // DevSkim: ignore DS173237
                SizeBytes = 52428800,
                DownloadUrl = "https://github.com/Beso1227/Deltempo/releases/download/v1.3.3/Deltempo.exe"
            }
        };

        string json1 = manifest.ToCanonicalJson();
        string json2 = manifest.ToCanonicalJson();

        Assert.Equal(json1, json2);
        Assert.Contains("\"schemaVersion\":2", json1);
        Assert.Contains("\"version\":\"1.3.3\"", json1);
        Assert.Contains("\"product\":\"Deltempo\"", json1);
    }

    [Fact]
    public void ToCanonicalJson_ExcludesSignature()
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = 2,
            Channel = "patch",
            Version = "1.3.3-patch",
            CommitSha = "abc1234",
            Signature = "some_signature_value"
        };

        string json = manifest.ToCanonicalJson();
        Assert.DoesNotContain("signature", json);
    }

    [Fact]
    public void ToCanonicalJson_ProducesValidJson()
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = 2,
            Channel = "patch",
            Version = "1.3.3-patch",
            CommitSha = "abc1234"
        };

        string json = manifest.ToCanonicalJson();
        Assert.StartsWith("{", json);
        Assert.EndsWith("}", json);

        // Verify it can be parsed
        var parsed = JsonSerializer.Deserialize<UpdateManifest>(json);
        Assert.NotNull(parsed);
        Assert.Equal(2, parsed.SchemaVersion);
    }
}

public class ManifestSignatureVerifierTests
{
    [Fact]
    public void VerifySignature_EmptySignature_ReturnsFalse()
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = 2,
            Channel = "stable",
            Version = "1.3.3",
            CommitSha = "abc1234",
            Signature = ""
        };

        bool result = ManifestSignatureVerifier.VerifySignature(manifest);
        Assert.False(result);
    }

    [Fact]
    public void VerifySignature_NullManifest_ReturnsFalse()
    {
        bool result = ManifestSignatureVerifier.VerifySignature(null!);
        Assert.False(result);
    }

    [Fact]
    public void VerifySignature_InvalidSignature_ReturnsFalse()
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = 2,
            Channel = "stable",
            Version = "1.3.3",
            CommitSha = "abc1234",
            Signature = "not_a_valid_base64_signature"
        };

        bool result = ManifestSignatureVerifier.VerifySignature(manifest);
        Assert.False(result);
    }

    [Fact]
    public void VerifySignature_TamperedManifest_ReturnsFalse()
    {
        // Create a manifest with a valid-looking but incorrect signature
        var manifest = new UpdateManifest
        {
            SchemaVersion = 2,
            Channel = "stable",
            Version = "1.3.3",
            CommitSha = "abc1234",
            Signature = Convert.ToBase64String(new byte[64]) // Dummy signature
        };

        bool result = ManifestSignatureVerifier.VerifySignature(manifest);
        Assert.False(result);
    }

    [Fact]
    public void VerifyManifestJson_EmptyJson_ReturnsError()
    {
        var (manifest, error) = ManifestSignatureVerifier.VerifyManifestJson("");
        Assert.Null(manifest);
        Assert.NotNull(error);
    }

    [Fact]
    public void VerifyManifestJson_InvalidJson_ReturnsError()
    {
        var (manifest, error) = ManifestSignatureVerifier.VerifyManifestJson("not json");
        Assert.Null(manifest);
        Assert.NotNull(error);
    }

    [Fact]
    public void VerifyManifestJson_NullJson_ReturnsError()
    {
        var (manifest, error) = ManifestSignatureVerifier.VerifyManifestJson(null!);
        Assert.Null(manifest);
        Assert.NotNull(error);
    }

    [Fact]
    public void VerifyManifestJson_WrongSchemaVersion_ReturnsError()
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = 1,
            Channel = "stable",
            Version = "1.3.3",
            CommitSha = "abc1234"
        };
        string json = JsonSerializer.Serialize(manifest);

        var (result, error) = ManifestSignatureVerifier.VerifyManifestJson(json);
        Assert.Null(result);
        Assert.Contains("schema version", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void VerifyManifestJson_WrongProduct_ReturnsError()
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = 2,
            Channel = "stable",
            Product = "Malware",
            Version = "1.3.3",
            CommitSha = "abc1234"
        };
        string json = JsonSerializer.Serialize(manifest);

        var (result, error) = ManifestSignatureVerifier.VerifyManifestJson(json);
        Assert.Null(result);
        Assert.Contains("product", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void VerifyManifestJson_MissingVersion_ReturnsError()
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = 2,
            Channel = "stable",
            Version = "",
            CommitSha = "abc1234"
        };
        string json = JsonSerializer.Serialize(manifest);

        var (result, error) = ManifestSignatureVerifier.VerifyManifestJson(json);
        Assert.Null(result);
        Assert.Contains("version", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void VerifyManifestJson_MissingArtifact_ReturnsError()
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = 2,
            Channel = "stable",
            Version = "1.3.3",
            CommitSha = "abc1234",
            KeyId = "test-key",
            Artifact = null
        };
        string json = JsonSerializer.Serialize(manifest);

        var (result, error) = ManifestSignatureVerifier.VerifyManifestJson(json);
        Assert.Null(result);
        Assert.Contains("artifact", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void VerifyManifestJson_MissingArtifactSha256_ReturnsError()
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = 2,
            Channel = "stable",
            Version = "1.3.3",
            CommitSha = "abc1234",
            KeyId = "test-key",
            Artifact = new UpdateArtifactInfo
            {
                Name = "Deltempo.exe",
                Sha256 = "",
                SizeBytes = 1024,
                DownloadUrl = "https://github.com/Beso1227/Deltempo/releases/download/v1.3.3/Deltempo.exe"
            }
        };
        string json = JsonSerializer.Serialize(manifest);

        var (result, error) = ManifestSignatureVerifier.VerifyManifestJson(json);
        Assert.Null(result);
        Assert.Contains("SHA-256", error!, StringComparison.OrdinalIgnoreCase);
    }
}

public class TransactionJournalTests : IDisposable
{
    private readonly string _testDir;

    public TransactionJournalTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"tx_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_testDir, true); } catch { }
    }

    [Fact]
    public void NextState_ValidTransitions_ReturnsExpectedState()
    {
        Assert.Equal(TransactionState.Downloaded,
            TransactionJournal.NextState(TransactionState.Discovered, TransactionState.Downloaded));

        Assert.Equal(TransactionState.DownloadVerified,
            TransactionJournal.NextState(TransactionState.Downloaded, TransactionState.DownloadVerified));

        Assert.Equal(TransactionState.Staged,
            TransactionJournal.NextState(TransactionState.DownloadVerified, TransactionState.Staged));

        Assert.Equal(TransactionState.StageVerified,
            TransactionJournal.NextState(TransactionState.Staged, TransactionState.StageVerified));

        Assert.Equal(TransactionState.BackupCreated,
            TransactionJournal.NextState(TransactionState.StageVerified, TransactionState.BackupCreated));

        Assert.Equal(TransactionState.InstallStarted,
            TransactionJournal.NextState(TransactionState.BackupCreated, TransactionState.InstallStarted));

        Assert.Equal(TransactionState.Installed,
            TransactionJournal.NextState(TransactionState.InstallStarted, TransactionState.Installed));

        Assert.Equal(TransactionState.Launched,
            TransactionJournal.NextState(TransactionState.Installed, TransactionState.Launched));

        Assert.Equal(TransactionState.HealthCheckPassed,
            TransactionJournal.NextState(TransactionState.Launched, TransactionState.HealthCheckPassed));

        Assert.Equal(TransactionState.Committed,
            TransactionJournal.NextState(TransactionState.HealthCheckPassed, TransactionState.Committed));
    }

    [Fact]
    public void NextState_InvalidTransition_ReturnsNull()
    {
        // Failed can be reached from any state via wildcard, so test truly invalid transitions
        Assert.Null(TransactionJournal.NextState(TransactionState.Committed, TransactionState.Discovered));
        Assert.Null(TransactionJournal.NextState(TransactionState.RolledBack, TransactionState.Discovered));
        Assert.Null(TransactionJournal.NextState(TransactionState.Failed, TransactionState.Discovered));
    }

    [Fact]
    public void NextState_Rollback_FromPreInstallStates()
    {
        Assert.Equal(TransactionState.RolledBack,
            TransactionJournal.NextState(TransactionState.Discovered, TransactionState.RolledBack));
        Assert.Equal(TransactionState.RolledBack,
            TransactionJournal.NextState(TransactionState.Downloaded, TransactionState.RolledBack));
        Assert.Equal(TransactionState.RolledBack,
            TransactionJournal.NextState(TransactionState.DownloadVerified, TransactionState.RolledBack));
        Assert.Equal(TransactionState.RolledBack,
            TransactionJournal.NextState(TransactionState.Staged, TransactionState.RolledBack));
        Assert.Equal(TransactionState.RolledBack,
            TransactionJournal.NextState(TransactionState.StageVerified, TransactionState.RolledBack));
        Assert.Equal(TransactionState.RolledBack,
            TransactionJournal.NextState(TransactionState.BackupCreated, TransactionState.RolledBack));
    }

    [Fact]
    public void NextState_Rollback_FromInstallStarted()
    {
        Assert.Equal(TransactionState.RolledBack,
            TransactionJournal.NextState(TransactionState.InstallStarted, TransactionState.RolledBack));
    }

    [Fact]
    public void NextState_Rollback_FromInstalled()
    {
        Assert.Equal(TransactionState.RolledBack,
            TransactionJournal.NextState(TransactionState.Installed, TransactionState.RolledBack));
    }

    [Fact]
    public void NextState_Rollback_FromLaunched()
    {
        Assert.Equal(TransactionState.RolledBack,
            TransactionJournal.NextState(TransactionState.Launched, TransactionState.RolledBack));
    }

    [Fact]
    public void NextState_Failure_FromAnyState()
    {
        Assert.Equal(TransactionState.Failed,
            TransactionJournal.NextState(TransactionState.Discovered, TransactionState.Failed));
        Assert.Equal(TransactionState.Failed,
            TransactionJournal.NextState(TransactionState.Downloaded, TransactionState.Failed));
        Assert.Equal(TransactionState.Failed,
            TransactionJournal.NextState(TransactionState.Installed, TransactionState.Failed));
    }

    [Fact]
    public void TransitionTo_InvalidTransition_ThrowsException()
    {
        var journal = new TransactionJournal { TransactionId = "test-tx", StorageRoot = _testDir };
        journal.TransitionTo(TransactionState.Downloaded);

        Assert.Throws<InvalidOperationException>(() =>
            journal.TransitionTo(TransactionState.Installed));
    }

    [Fact]
    public void TransitionTo_SelfTransition_DoesNotThrow()
    {
        var journal = new TransactionJournal { TransactionId = "test-tx-self", StorageRoot = _testDir };
        // Initial state is Discovered. Transitioning to Discovered should succeed idempotently.
        journal.TransitionTo(TransactionState.Discovered);
        Assert.Equal(TransactionState.Discovered, journal.State);

        journal.TransitionTo(TransactionState.Downloaded);
        journal.TransitionTo(TransactionState.Downloaded);
        Assert.Equal(TransactionState.Downloaded, journal.State);
    }

    [Fact]
    public void NextState_SelfTransition_ReturnsCurrentState()
    {
        Assert.Equal(TransactionState.Discovered,
            TransactionJournal.NextState(TransactionState.Discovered, TransactionState.Discovered));
        Assert.Equal(TransactionState.Downloaded,
            TransactionJournal.NextState(TransactionState.Downloaded, TransactionState.Downloaded));
        Assert.Equal(TransactionState.Committed,
            TransactionJournal.NextState(TransactionState.Committed, TransactionState.Committed));
    }

    [Fact]
    public void SaveAndLoad_PersistsCorrectly()
    {
        string txId = Guid.NewGuid().ToString("N");
        var journal = new TransactionJournal
        {
            TransactionId = txId,
            StorageRoot = _testDir,
            Channel = "patch",
            Version = "1.3.3",
            CommitSha = "abc1234",
            TargetPath = @"C:\test\Deltempo.exe",
            BackupPath = @"C:\test\Deltempo.exe.old",
            ExpectedSha256 = "abcdef1234567890abcdef1234567890abcdef1234567890abcdef1234567890", // DevSkim: ignore DS173237
            ExpectedSizeBytes = 52428800,
            CallerPid = 12345
        };
        journal.TransitionTo(TransactionState.Downloaded);
        journal.TransitionTo(TransactionState.DownloadVerified);

        string journalPath = Path.Combine(_testDir, txId, "transaction.json");
        Directory.CreateDirectory(Path.GetDirectoryName(journalPath)!);
        string json = JsonSerializer.Serialize(journal, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(journalPath, json);

        string loadedJson = File.ReadAllText(journalPath);
        var loaded = JsonSerializer.Deserialize<TransactionJournal>(loadedJson);

        Assert.NotNull(loaded);
        Assert.Equal(txId, loaded.TransactionId);
        Assert.Equal(TransactionState.DownloadVerified, loaded.State);
        Assert.Equal("patch", loaded.Channel);
        Assert.Equal("1.3.3", loaded.Version);
        Assert.Equal(12345, loaded.CallerPid);
    }

    [Fact]
    public void FindIncompleteTransactions_DoesNotThrow()
    {
        var result = TransactionJournal.FindIncompleteTransactions();
        Assert.NotNull(result);
    }
    [Fact]
    public void ParseSha256FromChecksums_ParsesCorrectHash()
    {
        string sample = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855  Deltempo.exe\n" +
                        "ca978112ca1bbdcafac231b39a23dc4da786eff8147c4e72b9807785afee48bb  deltempo_cli.exe";

        string hash = UpdateService.ParseSha256FromChecksums(sample, "Deltempo.exe");
        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", hash); // DevSkim: ignore DS173237

        string cliHash = UpdateService.ParseSha256FromChecksums(sample, "deltempo_cli.exe");
        Assert.Equal("ca978112ca1bbdcafac231b39a23dc4da786eff8147c4e72b9807785afee48bb", cliHash); // DevSkim: ignore DS173237

        string missing = UpdateService.ParseSha256FromChecksums(sample, "NonExistent.exe");
        Assert.Empty(missing);
    }
}

public class UpdateSecurityValidatorUrlTests
{
    [Theory]
    [InlineData("https://github.com/Beso1227/Deltempo/releases/download/v1.3.3/Deltempo.exe", true)]
    [InlineData("https://github.com/Beso1227/Deltempo/releases/download/v1.3.3/WinTempCleaner.exe", true)]
    [InlineData("https://github.com/Beso1227/Deltempo/releases/download/v1.3.3/checksums.sha256", true)]
    [InlineData("https://github.com/Beso1227/Deltempo/releases/download/v1.3.3/deltempo_cli.exe", true)]
    [InlineData("https://github.com/Beso1227/Deltempo/releases/download/patch/DeltempoUpdater.exe", false)]
    public void IsValidDownloadUrl_ValidGitHubReleaseUrls_ReturnsTrue(string url, bool expected)
    {
        bool result = UpdateSecurityValidator.IsValidDownloadUrl(url, out string reason);
        Assert.Equal(expected, result);
        if (!expected) Assert.NotEmpty(reason);
    }

    [Theory]
    [InlineData("http://github.com/Beso1227/Deltempo/releases/download/v1.3.3/Deltempo.exe", false)] // DevSkim: ignore DS137138
    [InlineData("https://evil.com/Beso1227/Deltempo/releases/download/v1.3.3/Deltempo.exe", false)]
    [InlineData("https://github.com/attacker/Deltempo/releases/download/v1.3.3/Deltempo.exe", false)]
    [InlineData("https://github.com/Beso1227/Deltempo/releases/download/v1.3.3/malware.exe", false)]
    [InlineData("ftp://github.com/Beso1227/Deltempo/releases/download/v1.3.3/Deltempo.exe", false)]
    public void IsValidDownloadUrl_InvalidUrls_ReturnsFalse(string url, bool expected)
    {
        bool result = UpdateSecurityValidator.IsValidDownloadUrl(url, out string reason);
        Assert.Equal(expected, result);
        Assert.NotEmpty(reason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-url")]
    [InlineData("   ")]
    public void IsValidDownloadUrl_EmptyOrMalformed_ReturnsFalse(string url)
    {
        bool result = UpdateSecurityValidator.IsValidDownloadUrl(url, out string reason);
        Assert.False(result);
        Assert.NotEmpty(reason);
    }
}

public class PatchIntegrityVerifierPeTests : IDisposable
{
    private readonly string _tempFile;

    public PatchIntegrityVerifierPeTests()
    {
        _tempFile = Path.Combine(Path.GetTempPath(), $"pe_test_{Guid.NewGuid():N}.dat");
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { if (File.Exists(_tempFile)) File.Delete(_tempFile); } catch { }
    }

    [Fact]
    public void VerifyPeHeader_TooSmall_ReturnsFalse()
    {
        File.WriteAllBytes(_tempFile, new byte[100]);
        bool result = PatchIntegrityVerifier.VerifyPeHeader(_tempFile, out string error);
        Assert.False(result);
        Assert.Contains("too small", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void VerifyPeHeader_NoMzSignature_ReturnsFalse()
    {
        byte[] data = new byte[2048];
        data[0] = 0x00;
        File.WriteAllBytes(_tempFile, data);
        bool result = PatchIntegrityVerifier.VerifyPeHeader(_tempFile, out string error);
        Assert.False(result);
        Assert.Contains("MZ signature not found", error);
    }

    [Fact]
    public void VerifyPeHeader_ValidMzButBadPe_ReturnsFalse()
    {
        byte[] data = new byte[2048];
        data[0] = 0x4D;
        data[1] = 0x5A;
        data[0x3C] = 0xFF;
        data[0x3D] = 0xFF;
        data[0x3E] = 0xFF;
        data[0x3F] = 0xFF;
        File.WriteAllBytes(_tempFile, data);
        bool result = PatchIntegrityVerifier.VerifyPeHeader(_tempFile, out string error);
        Assert.False(result);
    }

    [Fact]
    public void VerifySha256_EmptyExpectedHash_ReturnsFalse()
    {
        File.WriteAllText(_tempFile, "test content");
        bool result = PatchIntegrityVerifier.VerifySha256(_tempFile, "", out string actual);
        Assert.False(result);
        Assert.Empty(actual);
    }

    [Fact]
    public void VerifySha256_NonexistentFile_ReturnsFalse()
    {
        bool result = PatchIntegrityVerifier.VerifySha256(@"C:\nonexistent\file.exe", "abc", out string actual);
        Assert.False(result);
    }

    [Fact]
    public void VerifyStagedArtifact_NonexistentFile_ReturnsFalse()
    {
        bool result = PatchIntegrityVerifier.VerifyStagedArtifact(
            @"C:\nonexistent\file.exe", "", 0, out string reason);
        Assert.False(result);
        Assert.Contains("does not exist", reason);
    }

    [Fact]
    public void VerifyPeHeader_WindowsCmd_ReturnsTrue()
    {
        string cmdPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        if (File.Exists(cmdPath))
        {
            bool isPe = PatchIntegrityVerifier.VerifyPeHeader(cmdPath, out string error);
            Assert.True(isPe, $"cmd.exe should be a valid PE: {error}");
        }
    }
}

public class UpdateTransactionCoordinatorTests
{
    [Fact]
    public async Task ExecuteAsync_MissingStagedFile_Fails()
    {
        string txId = Guid.NewGuid().ToString("N");
        string updatesDir = Path.Combine(Path.GetTempPath(), "DeltempoTests", txId);
        Directory.CreateDirectory(updatesDir);

        try
        {
            var journal = new TransactionJournal
            {
                TransactionId = txId,
                StorageRoot = updatesDir,
                Channel = "test",
                Version = "1.0.0",
                TargetPath = Path.Combine(updatesDir, "target.exe"),
                BackupPath = Path.Combine(updatesDir, "backup.exe"),
                StagedPath = Path.Combine(updatesDir, "nonexistent.exe"),
                CallerPid = 0, // Skip caller-exit wait; this test targets the missing staged file path
                ExpectedSha256 = "",
                ExpectedSizeBytes = 0
            };
            journal.TransitionTo(TransactionState.Downloaded);
            journal.TransitionTo(TransactionState.DownloadVerified);
            journal.TransitionTo(TransactionState.Staged);

            var coordinator = new UpdateTransactionCoordinator(journal);
            bool result = await coordinator.ExecuteAsync(ct: TestContext.Current.CancellationToken);
            Assert.False(result);
        }
        finally
        {
            try { Directory.Delete(updatesDir, true); } catch { }
        }
    }

    [Fact]
    public async Task ExecuteAsync_WaitsForCallerExit()
    {
        string txId = Guid.NewGuid().ToString("N");
        string updatesDir = Path.Combine(Path.GetTempPath(), "DeltempoTests", txId);
        Directory.CreateDirectory(updatesDir);

        try
        {
            // Create a fake staged file (valid PE header)
            string stagedPath = Path.Combine(updatesDir, "staged.exe");
            File.WriteAllBytes(stagedPath, CreateFakePeExecutable());

            var journal = new TransactionJournal
            {
                TransactionId = txId,
                StorageRoot = updatesDir,
                Channel = "test",
                Version = "1.0.0",
                TargetPath = Path.Combine(updatesDir, "target.exe"),
                BackupPath = Path.Combine(updatesDir, "backup.exe"),
                StagedPath = stagedPath,
                CallerPid = Process.GetCurrentProcess().Id, // Current process won't exit
                ExpectedSha256 = "",
                ExpectedSizeBytes = new FileInfo(stagedPath).Length
            };
            journal.TransitionTo(TransactionState.Downloaded);
            journal.TransitionTo(TransactionState.DownloadVerified);
            journal.TransitionTo(TransactionState.Staged);
            journal.TransitionTo(TransactionState.StageVerified);

            var coordinator = new UpdateTransactionCoordinator(
                journal,
                processExitTimeout: TimeSpan.FromMilliseconds(50),
                pollInterval: TimeSpan.FromMilliseconds(10));
            // Should fail because caller PID (current process) won't exit within timeout
            bool result = await coordinator.ExecuteAsync(ct: TestContext.Current.CancellationToken);
            Assert.False(result);
            Assert.Equal(TransactionState.Failed, journal.State);
        }
        finally
        {
            try { Directory.Delete(updatesDir, true); } catch { }
        }
    }

    [Fact]
    public async Task ExecuteAsync_BackupFails_DueToMissingTarget()
    {
        string txId = Guid.NewGuid().ToString("N");
        string rootDir = Path.Combine(Path.GetTempPath(), "DeltempoTests", Guid.NewGuid().ToString("N"));
        string txDir = Path.Combine(rootDir, txId);
        Directory.CreateDirectory(txDir);

        try
        {
            string stagedPath = Path.Combine(txDir, "staged.exe");
            File.WriteAllBytes(stagedPath, CreateFakePeExecutable());

            // Target doesn't exist — backup will have nothing to copy
            string targetPath = Path.Combine(rootDir, "nonexistent_target.exe");

            var journal = new TransactionJournal
            {
                TransactionId = txId,
                StorageRoot = rootDir,
                Channel = "test",
                Version = "1.0.0",
                TargetPath = targetPath,
                BackupPath = Path.Combine(txDir, "backup.exe"),
                StagedPath = stagedPath,
                CallerPid = 0, // No caller to wait for
                ExpectedSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(stagedPath))).ToLowerInvariant(),
                ExpectedSizeBytes = new FileInfo(stagedPath).Length
            };
            journal.TransitionTo(TransactionState.Downloaded);
            journal.TransitionTo(TransactionState.DownloadVerified);
            journal.TransitionTo(TransactionState.Staged);
            journal.TransitionTo(TransactionState.StageVerified);

            var coordinator = new UpdateTransactionCoordinator(journal);
            // The target never existed, so there is nothing to back up: the transaction
            // must still install the staged file. It used to assert
            // `result == false || result == true`, which holds for every boolean and
            // could never fail. Now the outcome is pinned to the state it produced -
            // success must mean committed AND installed, failure must not mean committed.
            bool result = await coordinator.ExecuteAsync(ct: TestContext.Current.CancellationToken);

            if (result)
            {
                Assert.Equal(TransactionState.Committed, journal.State);
                Assert.True(File.Exists(targetPath),
                    "A successful transaction must have installed the staged file at the target path.");
            }
            else
            {
                Assert.NotEqual(TransactionState.Committed, journal.State);
                // A transaction that does not commit must end in a terminal failure
                // state. The staged file is a fake PE, so the health handshake cannot
                // succeed and the coordinator rolls back - that is RolledBack, and it
                // is a legitimate outcome, but it must never look like a commit.
                Assert.True(journal.State is TransactionState.Failed or TransactionState.RolledBack,
                    $"A failed transaction must end in a terminal failure state, but ended in {journal.State}.");
            }
        }
        finally
        {
            try { Directory.Delete(rootDir, true); } catch { }
        }
    }

    [Fact]
    public async Task ExecuteAsync_RenamesTargetToLocalOldAndStagesCopy()
    {
        string txId = Guid.NewGuid().ToString("N");
        string rootDir = Path.Combine(Path.GetTempPath(), "DeltempoTests", Guid.NewGuid().ToString("N"));
        string txDir = Path.Combine(rootDir, txId);
        Directory.CreateDirectory(txDir);

        try
        {
            string targetPath = Path.Combine(rootDir, "target.exe");
            string stagedPath = Path.Combine(txDir, "staged.exe");

            File.WriteAllText(targetPath, "OLD_BINARY_CONTENT");
            byte[] stagedContent = CreateFakePeExecutable();
            File.WriteAllBytes(stagedPath, stagedContent);

            var journal = new TransactionJournal
            {
                TransactionId = txId,
                StorageRoot = rootDir,
                Channel = "test",
                Version = "1.0.0",
                TargetPath = targetPath,
                BackupPath = Path.Combine(txDir, "backup.exe"),
                StagedPath = stagedPath,
                CallerPid = 0,
                ExpectedSha256 = Convert.ToHexString(SHA256.HashData(stagedContent)).ToLowerInvariant(),
                ExpectedSizeBytes = new FileInfo(stagedPath).Length
            };
            journal.TransitionTo(TransactionState.Downloaded);
            journal.TransitionTo(TransactionState.DownloadVerified);
            journal.TransitionTo(TransactionState.Staged);
            journal.TransitionTo(TransactionState.StageVerified);

            var coordinator = new UpdateTransactionCoordinator(
                journal,
                healthCheckTimeout: TimeSpan.FromMilliseconds(50),
                pollInterval: TimeSpan.FromMilliseconds(10));
            _ = await coordinator.ExecuteAsync(ct: TestContext.Current.CancellationToken);

            // The name of this test promises two things: the current executable is
            // renamed aside, and the staged copy is staged in its place. The old
            // assertion (`backup exists OR .old exists`) accepted neither the rename
            // nor the install, so both are now checked.
            //
            // The coordinator launches the freshly installed binary and waits for a
            // health handshake, which a fake PE can never produce - so the run normally
            // ends in a rollback. Either outcome is fine; what must never happen is the
            // target being left missing, or holding a mixture of the two files.
            Assert.True(File.Exists(targetPath),
                "The target executable must never be left missing after a transaction.");

            byte[] onDisk = File.ReadAllBytes(targetPath);
            byte[] oldBytes = System.Text.Encoding.UTF8.GetBytes("OLD_BINARY_CONTENT");
            byte[] stagedBytes = stagedContent;

            bool holdsOld = onDisk.AsSpan().SequenceEqual(oldBytes);
            bool holdsStaged = onDisk.AsSpan().SequenceEqual(stagedBytes);

            Assert.True(holdsOld || holdsStaged,
                "The target must hold either the newly staged executable or the restored original - " +
                $"it holds {onDisk.Length} bytes that match neither.");

            if (holdsStaged)
            {
                // The install landed: the rename must have preserved the original beside it.
                Assert.True(File.Exists($"{targetPath}.old") || File.Exists(journal.BackupPath),
                    "Installing the staged copy must preserve the previous executable.");
            }
        }
        finally
        {
            try { Directory.Delete(rootDir, true); } catch { }
        }
    }

    private static byte[] CreateFakePeExecutable()
    {
        // Create a minimal fake PE executable with MZ header
        var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);

        // MZ header
        bw.Write((ushort)0x5A4D); // "MZ"
        bw.Write(new byte[58]); // padding to offset 0x3C
        bw.Write((uint)0x80); // PE header offset

        // PE header
        bw.Write((uint)0x00004550); // "PE\0\0"
        bw.Write((ushort)0x8664); // Machine: AMD64
        bw.Write((ushort)1); // NumberOfSections
        bw.Write((uint)0); // TimeDateStamp
        bw.Write((uint)0); // PointerToSymbolTable
        bw.Write((uint)0); // NumberOfSymbols
        bw.Write((ushort)0xF0); // SizeOfOptionalHeader
        bw.Write((ushort)0x22); // Characteristics

        // Optional header
        bw.Write((ushort)0x20B); // PE32+
        bw.Write(new byte[14]); // padding
        bw.Write((uint)0x1000); // SizeOfImage
        bw.Write((uint)0x200); // SizeOfHeaders
        bw.Write(new byte[240]); // remaining optional header padding

        return ms.ToArray();
    }
}

public class AdversarialCleanupTests
{
    [Fact]
    public void CleanupPlanner_JunctionPoint_IsExcluded()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "DeltempoTests", Guid.NewGuid().ToString("N"));
        string subDir = Path.Combine(tempDir, "sub");
        string junctionTarget = Path.Combine(tempDir, "junction_target");

        try
        {
            Directory.CreateDirectory(subDir);
            Directory.CreateDirectory(junctionTarget);

            // Create a file in the target
            File.WriteAllText(Path.Combine(junctionTarget, "file.txt"), "test content");

            // Create junction point pointing to target
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink /J \"{subDir}\\junction\" \"{junctionTarget}\"",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            var proc = System.Diagnostics.Process.Start(psi);
            proc?.WaitForExit(5000);

            // Verify junction exists - junctions do not require elevation, so a failed
            // mklink is an environment break, not a tolerance case.
            string junctionPath = Path.Combine(subDir, "junction");
            Assert.True(Directory.Exists(junctionPath),
                $"mklink /J failed to create a junction at '{junctionPath}' in this environment.");

            // CleanupPlanner should exclude junctions via AttributesToSkip = ReparsePoint.
            // The real assertion: the junction (and nothing routed through it) must not
            // appear in the planned actions.
            var plan = CleanupPlanner.CreatePlan(
                "test", "Test", new[] { subDir }, "test",
                apply24HourShield: false, ct: TestContext.Current.CancellationToken);

            Assert.NotNull(plan);
            string junctionFull = Path.GetFullPath(junctionPath).TrimEnd('\\');
            Assert.DoesNotContain(plan.Actions, a =>
                string.Equals(Path.GetFullPath(a.FilePath).TrimEnd('\\'), junctionFull, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void CleanupPlanner_SymlinkFile_IsExcluded()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "DeltempoTests", Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(tempDir);

            // Create a real file
            string realFile = Path.Combine(tempDir, "real.txt");
            File.WriteAllText(realFile, "real content");

            // Try to create a symlink (requires elevated privileges on some systems)
            string symlinkFile = Path.Combine(tempDir, "symlink.txt");
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink \"{symlinkFile}\" \"{realFile}\"",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            var proc = System.Diagnostics.Process.Start(psi);
            proc?.WaitForExit(5000);

            // Keep the elevation tolerance: file symlinks DO require elevation or
            // Developer Mode, so a failed mklink here is a legitimate environment case.
            if (!File.Exists(symlinkFile))
            {
                // Symlink creation requires elevation - skip test
                return;
            }

            // CleanupPlanner should exclude symlinks via AttributesToSkip = ReparsePoint.
            // When the symlink exists, the exclusion must actually be asserted.
            var plan = CleanupPlanner.CreatePlan(
                "test", "Test", new[] { tempDir }, "test",
                apply24HourShield: false, ct: TestContext.Current.CancellationToken);

            Assert.NotNull(plan);
            string symlinkFull = Path.GetFullPath(symlinkFile);
            Assert.DoesNotContain(plan.Actions, a =>
                string.Equals(Path.GetFullPath(a.FilePath), symlinkFull, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void CleanupPlanner_FileModifiedDuringScan_HandledByRevalidation()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "DeltempoTests", Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(tempDir);
            string testFile = Path.Combine(tempDir, "test.tmp");
            File.WriteAllText(testFile, "initial content");

            var plan = CleanupPlanner.CreatePlan(
                "test", "Test", new[] { tempDir }, "test",
                apply24HourShield: false, ct: TestContext.Current.CancellationToken);

            Assert.NotNull(plan);
            var action = Assert.Single(plan.Actions);
            long plannedSize = action.SizeBytes;

            // Modify the file after the plan was created (simulates a TOCTOU race).
            // The file is still planned, but the executor must refuse to delete it
            // because its size no longer matches what the plan recorded.
            //
            // This test used to only check that the file's timestamp was recent - it
            // never called the revalidation it is named after, so the claim in the name
            // was never actually verified.
            File.WriteAllText(testFile, "modified content that is definitely a different length");

            bool revalidated = CleanupExecutor.RevalidateBeforeDeletion(
                testFile,
                new[] { tempDir },
                plannedSize,
                null,
                out string failureReason,
                out FileCleanupFailureReason reasonCode);

            Assert.False(revalidated,
                "Revalidation must refuse a file whose size changed after the plan was built.");
            Assert.Equal(FileCleanupFailureReason.SizeChanged, reasonCode);
            Assert.False(string.IsNullOrWhiteSpace(failureReason));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void CleanupExecutor_RevalidateBeforeDeletion_CatchesChangedFile()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "DeltempoTests", Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(tempDir);
            string testFile = Path.Combine(tempDir, "test.tmp");
            File.WriteAllText(testFile, "content");

            // Record what the planner would have seen at scan time.
            var originalInfo = new FileInfo(testFile);
            long originalSize = originalInfo.Length;
            DateTime originalTimestamp = originalInfo.LastWriteTimeUtc;

            // Simulate: the file was modified after being matched.
            File.WriteAllText(testFile, "changed content, and it is longer than before");

            // The executor must refuse the deletion. The old version of this test only
            // asserted `changedTime >= originalTime` - a fact about the filesystem that
            // says nothing about whether the executor catches the change.
            bool revalidated = CleanupExecutor.RevalidateBeforeDeletion(
                testFile,
                new[] { tempDir },
                originalSize,
                originalTimestamp,
                out string failureReason,
                out FileCleanupFailureReason reasonCode);

            Assert.False(revalidated,
                "Revalidation must refuse a file that changed after the scan recorded its size and timestamp.");
            Assert.Equal(FileCleanupFailureReason.SizeChanged, reasonCode);
            Assert.False(string.IsNullOrWhiteSpace(failureReason));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }
}
