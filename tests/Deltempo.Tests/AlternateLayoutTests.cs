using System;
using System.Collections.Generic;
using System.Linq;
using WinTempCleaner.Core.Discovery;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class AlternateLayoutTests
{
    private static List<FolderScanEntry> Entries()
    {
        return new List<FolderScanEntry>
        {
            new() { RelativePath = "docs\\a.txt", SizeBytes = 100 },
            new() { RelativePath = "docs\\deep\\b.txt", SizeBytes = 300 },
            new() { RelativePath = "media\\c.mp4", SizeBytes = 600 },
            new() { RelativePath = "zero.bin", SizeBytes = 0 },
        };
    }

    [Fact]
    public void Sunburst_DepthOneSweepsCoverFullCircleProportionally()
    {
        var root = FolderTreeBuilder.BuildTree(@"C:\data", Entries());

        var layout = SunburstLayoutEngine.Calculate(root);

        var depth1 = layout.Segments.Where(s => s.Depth == 1).ToList();
        double totalSweep = depth1.Sum(s => s.Sweep);
        Assert.True(Math.Abs(totalSweep - (Math.PI * 2)) < 1e-9,
            $"Depth-1 sweeps must sum to 2π, got {totalSweep}.");

        var media = depth1.Single(s => s.Node.Name == "media");
        Assert.True(Math.Abs(media.Sweep - (Math.PI * 2 * 0.6)) < 1e-9,
            "media owns 600 of 1000 bytes, so 60% of the circle.");
    }

    [Fact]
    public void Sunburst_NestedSegmentsStayInsideTheirParent()
    {
        var root = FolderTreeBuilder.BuildTree(@"C:\data", Entries());

        var layout = SunburstLayoutEngine.Calculate(root);

        var docs = layout.Segments.Single(s => s.Depth == 1 && s.Node.Name == "docs");
        var deepChildren = layout.Segments.Where(s => s.Depth == 2 &&
            (s.Node.Name == "deep" || s.Node.Name == "a.txt")).ToList();
        Assert.NotEmpty(deepChildren);
        foreach (var child in deepChildren)
        {
            Assert.True(child.StartAngle >= docs.StartAngle - 1e-9 &&
                        child.EndAngle <= docs.EndAngle + 1e-9,
                $"Child segment {child.Node.Name} escaped its parent sector.");
        }
        Assert.True(layout.OmittedItemCount >= 1, "The zero-byte file must be counted as omitted.");
    }

    [Fact]
    public void Circles_ContainedNonOverlappingAndAreaProportional()
    {
        var entries = new List<FolderScanEntry>
        {
            new() { RelativePath = "big.bin", SizeBytes = 400 },
            new() { RelativePath = "mid.bin", SizeBytes = 100 },
            new() { RelativePath = "small.bin", SizeBytes = 25 },
        };
        var root = FolderTreeBuilder.BuildTree(@"C:\data", entries);

        var layout = CirclePackLayoutEngine.Calculate(root);
        var tiles = layout.Tiles.Where(t => t.Depth == 1).ToList();
        Assert.Equal(3, tiles.Count);

        foreach (var tile in tiles)
        {
            double dist = Math.Sqrt((tile.CenterX * tile.CenterX) + (tile.CenterY * tile.CenterY));
            Assert.True(dist + tile.Radius <= 1.0 + 1e-9, $"{tile.Node.Name} escaped the parent circle.");
        }

        for (int i = 0; i < tiles.Count; i++)
        {
            for (int j = i + 1; j < tiles.Count; j++)
            {
                double dx = tiles[i].CenterX - tiles[j].CenterX;
                double dy = tiles[i].CenterY - tiles[j].CenterY;
                double dist = Math.Sqrt((dx * dx) + (dy * dy));
                Assert.True(dist >= tiles[i].Radius + tiles[j].Radius - 1e-9,
                    $"{tiles[i].Node.Name} overlaps {tiles[j].Node.Name}.");
            }
        }

        var big = tiles.Single(t => t.Node.Name == "big.bin");
        var small = tiles.Single(t => t.Node.Name == "small.bin");
        double areaRatio = (big.Radius * big.Radius) / (small.Radius * small.Radius);
        Assert.True(Math.Abs(areaRatio - 16d) < 0.01,
            $"Area ratio must track the 400:25 size ratio, got {areaRatio}.");
    }

    [Fact]
    public void Circles_CrowdedParentStillPlacesEverythingInside()
    {
        var entries = Enumerable.Range(0, 40)
            .Select(i => new FolderScanEntry { RelativePath = $"f{i}.bin", SizeBytes = 100 })
            .ToList();
        var root = FolderTreeBuilder.BuildTree(@"C:\data", entries);

        var layout = CirclePackLayoutEngine.Calculate(root);
        var tiles = layout.Tiles.Where(t => t.Depth == 1).ToList();

        Assert.Equal(40, tiles.Count);
        Assert.Equal(0, layout.OmittedItemCount);
        foreach (var tile in tiles)
        {
            double dist = Math.Sqrt((tile.CenterX * tile.CenterX) + (tile.CenterY * tile.CenterY));
            Assert.True(dist + tile.Radius <= 1.0 + 1e-9, "A placed circle escaped the parent.");
        }
    }

    [Fact]
    public void Circles_NestedChildrenPackInsideTheirFolderCircle()
    {
        var root = FolderTreeBuilder.BuildTree(@"C:\data", Entries());

        var layout = CirclePackLayoutEngine.Calculate(root, maxDepth: 3);

        var docs = layout.Tiles.Single(t => t.Depth == 1 && t.Node.Name == "docs");
        var nested = layout.Tiles.Where(t => t.Depth == 2 &&
            (t.Node.Name == "deep" || t.Node.Name == "a.txt")).ToList();
        Assert.NotEmpty(nested);
        foreach (var tile in nested)
        {
            double dx = tile.CenterX - docs.CenterX;
            double dy = tile.CenterY - docs.CenterY;
            double dist = Math.Sqrt((dx * dx) + (dy * dy));
            Assert.True(dist + tile.Radius <= docs.Radius + 1e-9,
                $"{tile.Node.Name} escaped the docs circle.");
        }
    }
}
