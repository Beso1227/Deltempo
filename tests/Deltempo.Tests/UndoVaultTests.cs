using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class UndoVaultTests : IDisposable
{
    private readonly string _srcDir;
    private readonly string _vaultDir;

    public UndoVaultTests()
    {
        _srcDir = Path.Combine(Path.GetTempPath(), "Deltempo_VaultSrc_" + Guid.NewGuid().ToString("N"));
        _vaultDir = Path.Combine(Path.GetTempPath(), "Deltempo_VaultStore_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_srcDir);
        Directory.CreateDirectory(_vaultDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        DeleteQuietly(_srcDir);
        DeleteQuietly(_vaultDir);
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Best-effort sandbox cleanup.
        }
    }

    [Fact]
    public async Task Protect_CopiesAndVerifiesWithoutTouchingTheOriginal()
    {
        string file = Path.Combine(_srcDir, "keep.bin");
        File.WriteAllBytes(file, new byte[] { 1, 2, 3, 4, 5 });

        var result = await UndoVaultService.ProtectFilesAsync(new[] { file }, _vaultDir, configuredMaxBytes: 1_000_000, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Success, result.Detail);
        Assert.NotNull(result.Run);
        Assert.True(File.Exists(file));
        var runs = UndoVaultService.LoadRuns(_vaultDir);
        var loaded = Assert.Single(runs);
        Assert.Equal(result.Run!.RunId, loaded.RunId);
        Assert.Equal(5, loaded.Entries[0].SizeBytes);
        Assert.False(string.IsNullOrWhiteSpace(loaded.Entries[0].Sha256Hex));
    }

    [Fact]
    public async Task Restore_RoundTripsBytesAndTimestamps()
    {
        string file = Path.Combine(_srcDir, "data.bin");
        File.WriteAllBytes(file, new byte[] { 9, 8, 7, 6 });
        var stamp = new DateTime(2025, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, stamp);

        var protect = await UndoVaultService.ProtectFilesAsync(new[] { file }, _vaultDir, configuredMaxBytes: 1_000_000, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(protect.Success, protect.Detail);
        File.Delete(file);

        var restore = await UndoVaultService.RestoreRunAsync(protect.Run!, _vaultDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, restore.RestoredCount);
        Assert.True(File.Exists(file));
        Assert.Equal(new byte[] { 9, 8, 7, 6 }, File.ReadAllBytes(file));
        var restoredStamp = File.GetLastWriteTimeUtc(file);
        Assert.True(Math.Abs((restoredStamp - stamp).TotalSeconds) < 2,
            $"Timestamp not restored: {restoredStamp:o} vs {stamp:o}");
    }

    [Fact]
    public async Task Restore_NeverOverwritesWhatIsAtTheOriginalPathNow()
    {
        string file = Path.Combine(_srcDir, "data.bin");
        File.WriteAllBytes(file, new byte[] { 1, 1, 1 });
        var protect = await UndoVaultService.ProtectFilesAsync(new[] { file }, _vaultDir, configuredMaxBytes: 1_000_000, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(protect.Success, protect.Detail);

        // Something new now lives at the original path.
        File.WriteAllBytes(file, new byte[] { 2, 2, 2, 2 });

        var restore = await UndoVaultService.RestoreRunAsync(protect.Run!, _vaultDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, restore.SkippedExistingCount);
        Assert.Equal(new byte[] { 2, 2, 2, 2 }, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task Restore_TamperedVaultCopyFailsVerificationAndIsNotRestored()
    {
        string file = Path.Combine(_srcDir, "data.bin");
        File.WriteAllBytes(file, new byte[] { 5, 5, 5, 5 });
        var protect = await UndoVaultService.ProtectFilesAsync(new[] { file }, _vaultDir, configuredMaxBytes: 1_000_000, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(protect.Success, protect.Detail);

        string vaultCopy = Path.Combine(_vaultDir, protect.Run!.RunId, protect.Run.Entries[0].VaultFileName);
        File.WriteAllBytes(vaultCopy, new byte[] { 9, 9, 9, 9 });
        File.Delete(file);

        var restore = await UndoVaultService.RestoreRunAsync(protect.Run, _vaultDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, restore.FailedCount);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task Protect_OverCapRefusesAndLeavesNoRunBehind()
    {
        string file = Path.Combine(_srcDir, "big.bin");
        File.WriteAllBytes(file, new byte[100]);

        var result = await UndoVaultService.ProtectFilesAsync(new[] { file }, _vaultDir, configuredMaxBytes: 10, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Contains("undeleted", result.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(UndoVaultService.LoadRuns(_vaultDir));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task Prune_DeletesExpiredRuns()
    {
        string file = Path.Combine(_srcDir, "data.bin");
        File.WriteAllBytes(file, new byte[42]);
        var protect = await UndoVaultService.ProtectFilesAsync(new[] { file }, _vaultDir, configuredMaxBytes: 1_000_000, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(protect.Success, protect.Detail);

        // Age the manifest beyond the retention window.
        string manifestPath = Path.Combine(_vaultDir, protect.Run!.RunId, "manifest.json");
        var run = JsonSerializer.Deserialize<UndoVaultRun>(File.ReadAllText(manifestPath))!;
        run.CreatedUtc = DateTime.UtcNow.AddDays(-60);
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(run));

        var (freed, deleted) = UndoVaultService.PruneExpired(_vaultDir, retentionDays: 30, configuredMaxBytes: 1_000_000);

        Assert.Equal(1, deleted);
        Assert.Equal(42, freed);
        Assert.Empty(UndoVaultService.LoadRuns(_vaultDir));
    }

    [Fact]
    public async Task Protect_PrunesExpiredRunsBeforeCapCheck()
    {
        // Fill the vault with an expired run, then protect under a cap that would
        // refuse if the expired run still counted. Protect must prune first.
        string oldFile = Path.Combine(_srcDir, "old.bin");
        File.WriteAllBytes(oldFile, new byte[500]);
        var first = await UndoVaultService.ProtectFilesAsync(new[] { oldFile }, _vaultDir, configuredMaxBytes: 1000, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.Success, first.Detail);

        string manifestPath = Path.Combine(_vaultDir, first.Run!.RunId, "manifest.json");
        var run = JsonSerializer.Deserialize<UndoVaultRun>(File.ReadAllText(manifestPath))!;
        run.CreatedUtc = DateTime.UtcNow.AddDays(-60);
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(run));

        string newFile = Path.Combine(_srcDir, "new.bin");
        File.WriteAllBytes(newFile, new byte[700]);
        var second = await UndoVaultService.ProtectFilesAsync(new[] { newFile }, _vaultDir, configuredMaxBytes: 1000, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(second.Success, second.Detail);
        var runs = UndoVaultService.LoadRuns(_vaultDir);
        Assert.Single(runs);
        Assert.Equal(second.Run!.RunId, runs[0].RunId);
    }

    [Fact]
    public async Task Restore_TamperedManifestPaths_AreRefused()
    {
        string file = Path.Combine(_srcDir, "data.bin");
        File.WriteAllBytes(file, new byte[] { 7, 7, 7 });
        var protect = await UndoVaultService.ProtectFilesAsync(new[] { file }, _vaultDir, configuredMaxBytes: 1_000_000, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(protect.Success, protect.Detail);
        File.Delete(file);

        // (a) VaultFileName traversing out of the run directory.
        string originalVaultName = protect.Run!.Entries[0].VaultFileName;
        var traversal = protect.Run;
        traversal.Entries[0].VaultFileName = "..\\..\\outside.bin";
        var r1 = await UndoVaultService.RestoreRunAsync(traversal, _vaultDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, r1.FailedCount);
        Assert.False(File.Exists(file));

        // (b) OriginalPath pointed at a protected personal library (Documents):
        // writable, so only the policy guard can refuse it.
        var protectedTarget = protect.Run;
        protectedTarget.Entries[0].VaultFileName = originalVaultName;
        protectedTarget.Entries[0].OriginalPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "deltempo-vault-probe-" + Guid.NewGuid().ToString("N") + ".txt");
        var r2 = await UndoVaultService.RestoreRunAsync(protectedTarget, _vaultDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, r2.FailedCount);
        Assert.False(File.Exists(file));
        Assert.False(File.Exists(protectedTarget.Entries[0].OriginalPath));
    }
}
