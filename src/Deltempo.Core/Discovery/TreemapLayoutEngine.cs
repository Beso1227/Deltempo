using System;
using System.Collections.Generic;
using System.Linq;

namespace WinTempCleaner.Core.Discovery;

public class TreemapNode<T> where T : class
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public T Item { get; set; }
    public double NormalizedArea { get; set; }

    public TreemapNode(T item, double x, double y, double width, double height)
    {
        Item = item;
        X = Math.Max(0, x);
        Y = Math.Max(0, y);
        Width = Math.Max(0, width);
        Height = Math.Max(0, height);
    }
}

public static class TreemapLayoutEngine
{
    public static List<TreemapNode<T>> CalculateLayout<T>(
        IEnumerable<T> items,
        Func<T, long> sizeSelector,
        double viewportWidth,
        double viewportHeight,
        int maxTiles = 150) where T : class
    {
        var result = new List<TreemapNode<T>>();
        if (viewportWidth <= 0 || viewportHeight <= 0) return result;

        var itemList = items
            .Where(x => sizeSelector(x) > 0)
            .OrderByDescending(sizeSelector)
            .Take(maxTiles)
            .ToList();

        if (itemList.Count == 0) return result;

        double totalSize = itemList.Sum(x => (double)sizeSelector(x));
        if (totalSize <= 0) return result;

        double totalArea = viewportWidth * viewportHeight;
        var areas = itemList.Select(item => ((double)sizeSelector(item) / totalSize) * totalArea).ToList();

        foreach (var rect in SquarifyAreas(areas, 0, 0, viewportWidth, viewportHeight))
        {
            result.Add(new TreemapNode<T>(
                itemList[rect.Index], rect.X, rect.Y, rect.Width, rect.Height));
        }

        return result;
    }

    /// <summary>
    /// The one squarified-treemap core (previously implemented twice - LayoutRow for
    /// flat lists and SquarifyRows for trees - each copying row lists and re-scanning
    /// Sum/Max/Min per candidate). Index-range based with running row aggregates:
    /// same row-building decisions, O(1) worst-aspect evaluation per candidate and
    /// zero list copies. Rects are emitted in input order.
    /// </summary>
    private static List<(int Index, double X, double Y, double Width, double Height)> SquarifyAreas(
        IReadOnlyList<double> areas,
        double x, double y, double width, double height)
    {
        var output = new List<(int Index, double X, double Y, double Width, double Height)>();
        double rx = x, ry = y, rw = width, rh = height;
        int start = 0;
        int n = areas.Count;

        while (start < n && rw > 1 && rh > 1)
        {
            if (n - start == 1)
            {
                output.Add((start, rx, ry, rw, rh));
                break;
            }

            bool isHorizontal = rw >= rh;
            double side = isHorizontal ? rh : rw;
            double sideSq = side * side;

            double Worst(double area, double max, double min)
            {
                double a2 = area * area;
                return Math.Max((sideSq * max) / a2, a2 / (sideSq * min));
            }

            int end = start + 1;
            double rowArea = areas[start], rowMax = rowArea, rowMin = rowArea;
            double currentWorst = Worst(rowArea, rowMax, rowMin);

            while (end < n)
            {
                double a = areas[end];
                double tArea = rowArea + a;
                double tMax = Math.Max(rowMax, a);
                double tMin = Math.Min(rowMin, a);
                double tWorst = Worst(tArea, tMax, tMin);
                if (tWorst <= currentWorst)
                {
                    rowArea = tArea;
                    rowMax = tMax;
                    rowMin = tMin;
                    currentWorst = tWorst;
                    end++;
                }
                else
                {
                    break;
                }
            }

            double thickness = rowArea / side;
            if (thickness <= 0)
            {
                break;
            }

            double offset = 0;
            for (int i = start; i < end; i++)
            {
                double length = areas[i] / thickness;
                if (isHorizontal)
                {
                    output.Add((i, rx, ry + offset, thickness, length));
                }
                else
                {
                    output.Add((i, rx + offset, ry, length, thickness));
                }

                offset += length;
            }

            if (isHorizontal)
            {
                rx += thickness;
                rw -= thickness;
            }
            else
            {
                ry += thickness;
                rh -= thickness;
            }

            start = end;
        }

        return output;
    }

    /// <summary>
    /// Lays out a folder tree: the node's children fill the rectangle,
    /// and a folder child is subdivided into its own children when its
    /// tile is large enough to read. Zero-byte items get no tile and are
    /// counted in <see cref="TreeLayoutResult.OmittedItemCount"/> rather
    /// than silently dropped from the accounting.
    /// </summary>
    public static TreeLayoutResult CalculateTreeLayout(
        DiskFolderNode node,
        double x,
        double y,
        double width,
        double height,
        int maxDepth = 4,
        double minSubdivideWidth = 90,
        double minSubdivideHeight = 64)
    {
        var result = new TreeLayoutResult();
        if (node == null || width <= 1 || height <= 1)
        {
            return result;
        }

        LayoutTreeChildren(node, x, y, width, height, 0, maxDepth, minSubdivideWidth, minSubdivideHeight, result);
        return result;
    }

    private static void LayoutTreeChildren(
        DiskFolderNode parent,
        double x,
        double y,
        double width,
        double height,
        int depth,
        int maxDepth,
        double minSubdivideWidth,
        double minSubdivideHeight,
        TreeLayoutResult result)
    {
        var visible = parent.Children.Where(c => c.SizeBytes > 0).ToList();
        result.OmittedItemCount += parent.Children.Count - visible.Count;
        if (visible.Count == 0 || width <= 1 || height <= 1)
        {
            return;
        }

        double totalSize = visible.Sum(c => (double)c.SizeBytes);
        if (totalSize <= 0)
        {
            return;
        }

        double totalArea = width * height;
        var areas = visible
            .Select(c => ((double)c.SizeBytes / totalSize) * totalArea)
            .ToList();

        foreach (var rect in SquarifyAreas(areas, x, y, width, height))
        {
            var rectNode = visible[rect.Index];
            result.Tiles.Add(new TreeTile
            {
                Node = rectNode,
                X = rect.X,
                Y = rect.Y,
                Width = rect.Width,
                Height = rect.Height,
                Depth = depth + 1,
            });

            if (!rectNode.IsFile &&
                !rectNode.IsFoldedOther &&
                depth + 1 < maxDepth &&
                rect.Width >= minSubdivideWidth &&
                rect.Height >= minSubdivideHeight)
            {
                const double pad = 2.0;
                LayoutTreeChildren(
                    rectNode,
                    rect.X + pad,
                    rect.Y + pad,
                    Math.Max(0, rect.Width - (2 * pad)),
                    Math.Max(0, rect.Height - (2 * pad)),
                    depth + 1,
                    maxDepth,
                    minSubdivideWidth,
                    minSubdivideHeight,
                    result);
            }
        }
    }
}
