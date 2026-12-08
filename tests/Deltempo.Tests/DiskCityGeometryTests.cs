using System;
using System.Collections.Generic;
using System.Linq;
using WinTempCleaner.Core.Discovery;
using Xunit;

namespace Deltempo.Tests;

public class DiskCityGeometryTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

    private static TreeTile Tile(string name, long size, double x, double y, double w, double h, DateTime lastWriteUtc)
    {
        return new TreeTile
        {
            Node = new DiskFolderNode
            {
                Name = name,
                SizeBytes = size,
                FileCount = 1,
                LastWriteUtc = lastWriteUtc,
            },
            X = x,
            Y = y,
            Width = w,
            Height = h,
            Depth = 1,
        };
    }

    [Fact]
    public void BuildBoxes_HeightGrowsWithStaleness()
    {
        var tiles = new[]
        {
            Tile("fresh.bin", 100, 0, 0, 40, 40, Now.AddDays(-1)),
            Tile("old.bin", 100, 50, 0, 40, 40, Now.AddDays(-3650)),
        };

        var boxes = DiskCityGeometry.BuildBoxes(tiles, Now, maxHeightPx: 200);

        var fresh = boxes.Single(b => b.Node.Name == "fresh.bin");
        var old = boxes.Single(b => b.Node.Name == "old.bin");
        Assert.True(old.HeightPx > fresh.HeightPx);
        Assert.Equal(200, old.HeightPx, 6);
        Assert.True(fresh.HeightPx < 10, $"Fresh box should be nearly flat, got {fresh.HeightPx}.");
    }

    [Fact]
    public void BuildBoxes_SortedBackToFrontByFootprintSum()
    {
        var tiles = new[]
        {
            Tile("front.bin", 100, 60, 60, 30, 30, Now.AddDays(-5)),
            Tile("back.bin", 100, 0, 0, 30, 30, Now.AddDays(-5)),
            Tile("middle.bin", 100, 30, 30, 30, 30, Now.AddDays(-5)),
        };

        var boxes = DiskCityGeometry.BuildBoxes(tiles, Now, maxHeightPx: 100);

        Assert.Equal(new[] { "back.bin", "middle.bin", "front.bin" }, boxes.Select(b => b.Node.Name));
    }

    [Fact]
    public void BuildBoxes_SkipsZeroSizeAndDegenerateTiles()
    {
        var tiles = new[]
        {
            Tile("real.bin", 100, 0, 0, 40, 40, Now.AddDays(-5)),
            Tile("zero.bin", 0, 50, 0, 40, 40, Now.AddDays(-5)),
            Tile("flat.bin", 100, 0, 50, 0, 40, Now.AddDays(-5)),
        };

        var boxes = DiskCityGeometry.BuildBoxes(tiles, Now, maxHeightPx: 100);

        var only = Assert.Single(boxes);
        Assert.Equal("real.bin", only.Node.Name);
    }

    [Fact]
    public void BuildBoxes_FootprintMatchesTileExactly()
    {
        var tiles = new[] { Tile("a.bin", 100, 12.5, 20, 33, 44, Now.AddDays(-30)) };

        var box = DiskCityGeometry.BuildBoxes(tiles, Now, maxHeightPx: 100).Single();

        Assert.Equal(12.5, box.FootprintX);
        Assert.Equal(20, box.FootprintY);
        Assert.Equal(33, box.FootprintWidth);
        Assert.Equal(44, box.FootprintHeight);
        Assert.Equal(30d, box.StalenessDays, 6);
    }
}
