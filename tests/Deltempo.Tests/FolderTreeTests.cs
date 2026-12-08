using System;
using System.Collections.Generic;
using System.Linq;
using WinTempCleaner.Core.Discovery;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class FolderTreeTests
{
    private static List<FolderScanEntry> SampleEntries()
    {
        return new List<FolderScanEntry>
        {
            new() { RelativePath = "docs\\a.txt", SizeBytes = 100, LastWriteUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
            new() { RelativePath = "docs\\deep\\b.txt", SizeBytes = 300, LastWriteUtc = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc) },
            new() { RelativePath = "media\\c.mp4", SizeBytes = 600, LastWriteUtc = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc) },
            new() { RelativePath = "zero.bin", SizeBytes = 0 },
        };
    }

    [Fact]
    public void BuildTree_AggregatesSizesCountsAndTimestamps()
    {
        var root = FolderTreeBuilder.BuildTree(@"C:\data", SampleEntries());

        Assert.Equal(1000, root.SizeBytes);
        Assert.Equal(4, root.FileCount);
        Assert.Equal(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc), root.LastWriteUtc);

        var docs = root.FindChild("docs");
        Assert.NotNull(docs);
        Assert.Equal(400, docs!.SizeBytes);
        Assert.Equal(2, docs.FileCount);

        var media = root.FindChild("media");
        Assert.NotNull(media);
        Assert.Equal(600, media!.SizeBytes);
    }

    [Fact]
    public void BuildTree_DropsEntriesThatEscapeTheRoot()
    {
        var entries = SampleEntries();
        entries.Add(new FolderScanEntry { RelativePath = "..\\evil.txt", SizeBytes = 9999 });
        entries.Add(new FolderScanEntry { RelativePath = "docs\\..\\..\\evil2.txt", SizeBytes = 9999 });

        var root = FolderTreeBuilder.BuildTree(@"C:\data", entries);

        Assert.Equal(1000, root.SizeBytes);
        Assert.Equal(4, root.FileCount);
    }

    [Fact]
    public void FoldChildren_KeepsLargestAndFoldsTheTailWithExactCounts()
    {
        var entries = new List<FolderScanEntry>();
        for (int i = 0; i < 10; i++)
        {
            entries.Add(new FolderScanEntry { RelativePath = $"f{i}.bin", SizeBytes = (10 - i) * 100 });
        }

        var root = FolderTreeBuilder.BuildTree(@"C:\data", entries);
        FolderTreeBuilder.FoldChildren(root, maxChildren: 4);

        Assert.Equal(4, root.Children.Count);
        var other = Assert.Single(root.Children, c => c.IsFoldedOther);
        Assert.Equal(7, other.FoldedItemCount);
        Assert.Equal(2800, other.SizeBytes);
        Assert.Equal(7, other.FileCount);
        // Folding never changes the totals the map claims.
        Assert.Equal(5500, root.SizeBytes);
        Assert.Equal(10, root.Children.Sum(c => c.FileCount));
    }

    [Fact]
    public void CalculateTreeLayout_TilesStayInBoundsAndCoverTheViewport()
    {
        var root = FolderTreeBuilder.BuildTree(@"C:\data", SampleEntries());

        var layout = TreemapLayoutEngine.CalculateTreeLayout(root, 0, 0, 800, 600);

        Assert.NotEmpty(layout.Tiles);
        foreach (var tile in layout.Tiles.Where(t => t.Depth == 1))
        {
            Assert.True(tile.X >= 0 && tile.Y >= 0, "Tile origin escaped the viewport.");
            Assert.True(tile.X + tile.Width <= 800.01, "Tile escaped the right edge.");
            Assert.True(tile.Y + tile.Height <= 600.01, "Tile escaped the bottom edge.");
            Assert.True(tile.Width > 0 && tile.Height > 0, "Tile must have positive area.");
        }

        double topLevelArea = layout.Tiles.Where(t => t.Depth == 1).Sum(t => t.Width * t.Height);
        Assert.True(Math.Abs(topLevelArea - (800d * 600d)) < 1.0,
            $"Depth-1 tiles must tile the viewport exactly, got {topLevelArea}.");
    }

    [Fact]
    public void CalculateTreeLayout_OmitsZeroByteFilesAndCountsThem()
    {
        var root = FolderTreeBuilder.BuildTree(@"C:\data", SampleEntries());

        var layout = TreemapLayoutEngine.CalculateTreeLayout(root, 0, 0, 800, 600);

        Assert.Contains(layout.Tiles, t => t.Node.Name == "c.mp4");
        Assert.DoesNotContain(layout.Tiles, t => t.Node.Name == "zero.bin");
        Assert.True(layout.OmittedItemCount >= 1, "The zero-byte file must be counted as omitted, not hidden.");
    }

    [Fact]
    public void CalculateTreeLayout_SubdividesLargeFolderTiles()
    {
        var root = FolderTreeBuilder.BuildTree(@"C:\data", SampleEntries());

        var layout = TreemapLayoutEngine.CalculateTreeLayout(root, 0, 0, 1200, 900);

        // docs owns 40% of a big viewport, so its children get tiles too.
        Assert.Contains(layout.Tiles, t => t.Depth >= 2 && t.Node.Name == "b.txt");
    }
}
