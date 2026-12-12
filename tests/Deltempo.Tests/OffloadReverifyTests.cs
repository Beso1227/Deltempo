using System.IO;
using System.Text.Json;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins offload phase-2 safety: the source is re-verified against the copied bytes
/// immediately before recycling, so a file changed after verification (live log/DB
/// appended by its owner) keeps its newest bytes; and the on-disk manifest is
/// rewritten after phase 2 with true statuses instead of the preliminary copy that
/// claimed Offloaded (enum default) before anything was recycled.
/// </summary>
public class OffloadReverifyTests : IDisposable
{
    private readonly string _srcDir;
    private readonly string _destDir;

    public OffloadReverifyTests()
    {
        _srcDir = Path.Combine(Path.GetTempPath(), "Deltempo_OffloadSrc_" + Guid.NewGuid().ToString("N"));
        _destDir = Path.Combine(Path.GetTempPath(), "Deltempo_OffloadDst_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_srcDir);
        Directory.CreateDirectory(_destDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_srcDir, recursive: true); } catch { }
        try { Directory.Delete(_destDir, recursive: true); } catch { }
    }

    [Fact]
    public async Task SourceChangedAfterVerify_OriginalIsKeptAndManifestTellsTruth()
    {
        string a = Path.Combine(_srcDir, "a.bin");
        string b = Path.Combine(_srcDir, "b.bin");
        File.WriteAllBytes(a, new byte[64]);
        File.WriteAllBytes(b, new byte[64]);

        // The real default recycle is injected by the product; tests inject a fake
        // that simulates a sibling writer appending to b while a is recycled.
        bool FakeRecycle(string path)
        {
            if (string.Equals(path, a, StringComparison.OrdinalIgnoreCase))
            {
                File.AppendAllText(b, "drift-after-verify");
            }

            return true;
        }

        var result = await OffloadService.OffloadFilesAsync(
            new[] { a, b }, _destDir, recycleAction: FakeRecycle, cancellationToken: TestContext.Current.CancellationToken);

        var itemA = result.Items.Single(i => i.SourcePath == a);
        var itemB = result.Items.Single(i => i.SourcePath == b);

        Assert.Equal(OffloadItemStatus.Offloaded, itemA.Status);
        Assert.Equal(OffloadItemStatus.RecycleFailedOriginalKept, itemB.Status);
        Assert.Contains("changed after", itemB.Detail, StringComparison.OrdinalIgnoreCase);

        // b's newest bytes survive in place; its destination copy holds the verified ones.
        Assert.True(File.Exists(b));
        Assert.EndsWith("drift-after-verify", File.ReadAllText(b), StringComparison.Ordinal);
        Assert.Equal(64, new FileInfo(itemB.DestinationPath).Length);

        // Manifest on disk reflects phase-2 truth, not the preliminary Offloaded default.
        Assert.NotNull(result.ManifestPath);
        var manifested = JsonSerializer.Deserialize<List<OffloadItemResult>>(File.ReadAllText(result.ManifestPath!))!;
        Assert.Equal(OffloadItemStatus.RecycleFailedOriginalKept,
            manifested.Single(i => i.SourcePath == b).Status);
        Assert.Equal(OffloadItemStatus.Offloaded,
            manifested.Single(i => i.SourcePath == a).Status);
    }
}
