using System;
using System.Collections.Generic;
using System.Linq;

namespace WinTempCleaner.Core.Discovery;

/// <summary>
/// One isometric building: treemap footprint plus a height encoding
/// staleness (how long since anything inside it changed).
/// </summary>
public sealed class DiskCityBox
{
    public DiskFolderNode Node { get; set; } = new();
    public double FootprintX { get; set; }
    public double FootprintY { get; set; }
    public double FootprintWidth { get; set; }
    public double FootprintHeight { get; set; }
    public double HeightPx { get; set; }
    public double StalenessDays { get; set; }
}

/// <summary>
/// Builds Disk City boxes from treemap tiles. Footprint is bytes
/// (the treemap's own tiling, so City and Treemap read as the same
/// arrangement from two angles); height is staleness on a square-
/// root scale capped at ten years. Boxes come back in painter's
/// order (back to front by footprint x+y).
/// </summary>
public static class DiskCityGeometry
{
    private const double MaxStalenessDays = 3650;

    public static List<DiskCityBox> BuildBoxes(
        IEnumerable<TreeTile> tiles,
        DateTime nowUtc,
        double maxHeightPx)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var boxes = new List<DiskCityBox>();
        foreach (var tile in tiles.Where(t => t.Node.SizeBytes > 0 && t.Width > 0 && t.Height > 0))
        {
            double staleness = Math.Max(0, (nowUtc - tile.Node.LastWriteUtc).TotalDays);
            double normalized = Math.Min(1, Math.Sqrt(staleness / MaxStalenessDays));
            boxes.Add(new DiskCityBox
            {
                Node = tile.Node,
                FootprintX = tile.X,
                FootprintY = tile.Y,
                FootprintWidth = tile.Width,
                FootprintHeight = tile.Height,
                StalenessDays = staleness,
                HeightPx = normalized * Math.Max(0, maxHeightPx),
            });
        }

        boxes.Sort((a, b) =>
        {
            double sumA = a.FootprintX + a.FootprintY;
            double sumB = b.FootprintX + b.FootprintY;
            int bySum = sumA.CompareTo(sumB);
            return bySum != 0 ? bySum : a.FootprintX.CompareTo(b.FootprintX);
        });
        return boxes;
    }
}
