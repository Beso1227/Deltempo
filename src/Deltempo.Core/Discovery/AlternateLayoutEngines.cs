using System;
using System.Collections.Generic;
using System.Linq;

namespace WinTempCleaner.Core.Discovery;

/// <summary>One annular sector of a sunburst layout, in unit space.</summary>
public sealed class SunburstSegment
{
    public DiskFolderNode Node { get; set; } = new();
    public double StartAngle { get; set; }
    public double EndAngle { get; set; }
    public double InnerRadius { get; set; }
    public double OuterRadius { get; set; }
    public int Depth { get; set; }
    public double Sweep => EndAngle - StartAngle;
}

public sealed class SunburstLayoutResult
{
    public List<SunburstSegment> Segments { get; set; } = new();
    public int OmittedItemCount { get; set; }
}

/// <summary>
/// Sunburst layout: angle is proportional to bytes, depth is a ring.
/// Zero-byte items are counted as omitted, never silently dropped.
/// </summary>
public static class SunburstLayoutEngine
{
    public static SunburstLayoutResult Calculate(
        DiskFolderNode node,
        int maxDepth = 4)
    {
        var result = new SunburstLayoutResult();
        if (node == null)
        {
            return result;
        }

        double ringThickness = 1d / Math.Max(1, maxDepth);
        LayoutChildren(node, -Math.PI / 2, Math.PI * 2, 0, ringThickness, maxDepth, result);
        return result;
    }

    private static void LayoutChildren(
        DiskFolderNode parent,
        double startAngle,
        double sweepAngle,
        int depth,
        double ringThickness,
        int maxDepth,
        SunburstLayoutResult result)
    {
        var visible = parent.Children.Where(c => c.SizeBytes > 0).ToList();
        result.OmittedItemCount += parent.Children.Count - visible.Count;
        if (visible.Count == 0)
        {
            return;
        }

        double total = visible.Sum(c => (double)c.SizeBytes);
        if (total <= 0)
        {
            return;
        }

        double inner = depth * ringThickness;
        double outer = (depth + 1) * ringThickness;
        double cursor = startAngle;
        foreach (var child in visible)
        {
            double childSweep = sweepAngle * (child.SizeBytes / total);
            result.Segments.Add(new SunburstSegment
            {
                Node = child,
                StartAngle = cursor,
                EndAngle = cursor + childSweep,
                InnerRadius = inner,
                OuterRadius = outer,
                Depth = depth + 1,
            });

            if (!child.IsFile && !child.IsFoldedOther && depth + 1 < maxDepth)
            {
                LayoutChildren(child, cursor, childSweep, depth + 1, ringThickness, maxDepth, result);
            }

            cursor += childSweep;
        }
    }
}

/// <summary>One positioned circle of a circle-pack layout, in root unit space.</summary>
public sealed class CircleTile
{
    public DiskFolderNode Node { get; set; } = new();
    public double CenterX { get; set; }
    public double CenterY { get; set; }
    public double Radius { get; set; }
    public int Depth { get; set; }
}

public sealed class CircleLayoutResult
{
    public List<CircleTile> Tiles { get; set; } = new();
    public int OmittedItemCount { get; set; }
}

/// <summary>
/// Circle packing: each circle's AREA is proportional to its bytes
/// among its siblings. Circles are shelf-packed in rows and the
/// arrangement is scaled so its enclosing circle matches the
/// parent, which guarantees containment and non-overlap while
/// keeping radii exactly proportional. Zero-byte items are counted
/// as omitted.
/// </summary>
public static class CirclePackLayoutEngine
{

    public static CircleLayoutResult Calculate(DiskFolderNode node, int maxDepth = 3)
    {
        var result = new CircleLayoutResult();
        if (node == null)
        {
            return result;
        }

        PackChildren(node, 0, 0, 1, 0, maxDepth, result);
        return result;
    }

    private static void PackChildren(
        DiskFolderNode parent,
        double centerX,
        double centerY,
        double parentRadius,
        int depth,
        int maxDepth,
        CircleLayoutResult result)
    {
        var visible = parent.Children.Where(c => c.SizeBytes > 0).ToList();
        result.OmittedItemCount += parent.Children.Count - visible.Count;
        if (visible.Count == 0)
        {
            return;
        }

        // Shelf-pack circles of radius sqrt(size) into rows, then scale the
        // whole arrangement so its enclosing circle matches the parent.
        // Radii stay exactly proportional (area tracks bytes); every
        // sibling is placed, and containment holds by construction.
        double targetWidth = 2.3 * Math.Sqrt(visible.Sum(c => (double)c.SizeBytes));
        var local = new List<(DiskFolderNode Node, double X, double Y, double R)>();
        double x = 0, y = 0, rowHeight = 0, maxX = 0;
        foreach (var child in visible)
        {
            double r = Math.Sqrt(child.SizeBytes);
            if (x > 0 && x + (2 * r) > targetWidth)
            {
                y += rowHeight;
                x = 0;
                rowHeight = 0;
            }

            local.Add((child, x + r, y + r, r));
            x += 2 * r;
            maxX = Math.Max(maxX, x);
            rowHeight = Math.Max(rowHeight, 2 * r);
        }

        double bboxCenterX = maxX / 2;
        double bboxCenterY = (y + rowHeight) / 2;
        double enclosing = local.Max(p =>
        {
            double dx = p.X - bboxCenterX;
            double dy = p.Y - bboxCenterY;
            return Math.Sqrt((dx * dx) + (dy * dy)) + p.R;
        });
        double scale = enclosing > 0 ? parentRadius / enclosing : 0;

        foreach (var p in local)
        {
            double tileX = centerX + ((p.X - bboxCenterX) * scale);
            double tileY = centerY + ((p.Y - bboxCenterY) * scale);
            double tileR = p.R * scale;
            result.Tiles.Add(new CircleTile
            {
                Node = p.Node,
                CenterX = tileX,
                CenterY = tileY,
                Radius = tileR,
                Depth = depth + 1,
            });

            if (!p.Node.IsFile && !p.Node.IsFoldedOther && depth + 1 < maxDepth)
            {
                PackChildren(p.Node, tileX, tileY, tileR, depth + 1, maxDepth, result);
            }
        }
    }
}
