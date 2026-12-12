using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class OffloadServiceTests : IDisposable
{
    private readonly string _srcDir;
    private readonly string _destDir;

    public OffloadServiceTests()
    {
        _srcDir = Path.Combine(Path.GetTempPath(), "Deltempo_OffloadSrc_" + Guid.NewGuid().ToString("N"));
        _destDir = Path.Combine(Path.GetTempPath(), "Deltempo_OffloadDst_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_srcDir);
        Directory.CreateDirectory(_destDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        DeleteQuietly(_srcDir);
        DeleteQuietly(_destDir);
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

    private string WriteSource(string name, byte fill, int bytes)
    {
        string path = Path.Combine(_srcDir, name);
        var data = new byte[bytes];
        Array.Fill(data, fill);
        File.WriteAllBytes(path, data);
        return path;
    }

    [Fact]
    public async Task Offload_VerifiesEveryCopyBeforeRecyclingAnyOriginal()
    {
        string a = WriteSource("a.bin", 0x41, 100);
        string b = WriteSource("b.bin", 0x42, 250);
        var recycled = new List<string>();

        var result = await OffloadService.OffloadFilesAsync(
            new[] { a, b }, _destDir,
            recycleAction: p => { recycled.Add(p); return File.Exists(p) && DeleteAsRecycle(p); }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(350, result.TotalOffloadedBytes);
        Assert.Equal(2, recycled.Count);
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
        Assert.True(File.Exists(Path.Combine(_destDir, "a.bin")));
        Assert.True(File.Exists(Path.Combine(_destDir, "b.bin")));
        Assert.All(result.Items, i => Assert.False(string.IsNullOrWhiteSpace(i.Sha256Hex)));
        Assert.NotNull(result.ManifestPath);
        Assert.True(File.Exists(result.ManifestPath));
        Assert.Contains(result.Items[0].Sha256Hex, File.ReadAllText(result.ManifestPath!));
    }

    private static bool DeleteAsRecycle(string path)
    {
        File.Delete(path);
        return true;
    }

    [Fact]
    public async Task Offload_ExistingDestinationRollsBackTheWholeBatch()
    {
        string a = WriteSource("a.bin", 0x41, 100);
        string b = WriteSource("b.bin", 0x42, 250);
        File.WriteAllBytes(Path.Combine(_destDir, "b.bin"), new byte[999]);
        int recycleCalls = 0;

        var result = await OffloadService.OffloadFilesAsync(
            new[] { a, b }, _destDir,
            recycleAction: _ => { recycleCalls++; return true; }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, result.SucceededCount);
        Assert.Equal(0, recycleCalls);
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(b));
        Assert.False(File.Exists(Path.Combine(_destDir, "a.bin")), "The verified copy must be rolled back.");
        Assert.Equal(999, new FileInfo(Path.Combine(_destDir, "b.bin")).Length);
        Assert.Contains(result.Items, i => i.Status == OffloadItemStatus.DestinationExists);
        Assert.Contains(result.Items, i => i.Status == OffloadItemStatus.RolledBack);
    }

    [Fact]
    public async Task Offload_VerifyMismatchDiscardsCopyAndKeepsOriginal()
    {
        string a = WriteSource("a.bin", 0x41, 100);

        var result = await OffloadService.OffloadFilesAsync(
            new[] { a }, _destDir,
            recycleAction: _ => throw new InvalidOperationException("Recycle must never run after a failed verify."),
            copyOverride: (src, dst) => File.WriteAllBytes(dst, new byte[100]), cancellationToken: TestContext.Current.CancellationToken);

        var item = Assert.Single(result.Items);
        Assert.Equal(OffloadItemStatus.VerifyFailed, item.Status);
        Assert.True(File.Exists(a));
        Assert.False(File.Exists(Path.Combine(_destDir, "a.bin")));
    }

    [Fact]
    public async Task Offload_RecycleRefusalKeepsVerifiedCopyBesideOriginal()
    {
        string a = WriteSource("a.bin", 0x41, 100);

        var result = await OffloadService.OffloadFilesAsync(
            new[] { a }, _destDir,
            recycleAction: _ => false, cancellationToken: TestContext.Current.CancellationToken);

        var item = Assert.Single(result.Items);
        Assert.Equal(OffloadItemStatus.RecycleFailedOriginalKept, item.Status);
        Assert.Equal(0, result.TotalOffloadedBytes);
        Assert.True(File.Exists(a));
        Assert.True(File.Exists(Path.Combine(_destDir, "a.bin")));
    }

    [Fact]
    public async Task Offload_ProtectedFileIsRefusedAndBatchRollsBack()
    {
        string a = WriteSource("a.bin", 0x41, 100);
        string protectedFile = Path.Combine(Environment.SystemDirectory, "kernel32.dll");
        Assert.True(File.Exists(protectedFile), "Test host must have kernel32.dll.");

        var result = await OffloadService.OffloadFilesAsync(
            new[] { a, protectedFile }, _destDir,
            recycleAction: _ => throw new InvalidOperationException("Recycle must never run for a refused batch."), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains(result.Items, i => i.Status == OffloadItemStatus.ProtectedRefused);
        Assert.True(File.Exists(a));
        Assert.False(File.Exists(Path.Combine(_destDir, "a.bin")));
        Assert.Equal(0, result.SucceededCount);
    }

    [Fact]
    public async Task Offload_MissingSourceFailsWithoutTouchingOthers()
    {
        string missing = Path.Combine(_srcDir, "missing.bin");

        var result = await OffloadService.OffloadFilesAsync(
            new[] { missing }, _destDir,
            recycleAction: _ => true, cancellationToken: TestContext.Current.CancellationToken);

        var item = Assert.Single(result.Items);
        Assert.Equal(OffloadItemStatus.CopyFailed, item.Status);
        Assert.Empty(Directory.EnumerateFiles(_destDir, "*.bin"));
    }
}
