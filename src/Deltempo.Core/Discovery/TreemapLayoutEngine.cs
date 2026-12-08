using System;
using System.Collections.Generic;
using System.Linq;

namespace WinTempCleaner.Core.Discovery;

public interface ITreemapItem
{
    string Id { get; }
    string Title { get; }
    long SizeBytes { get; }
    string Category { get; }
}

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
        var normalizedItems = itemList.Select(item => (
            Item: item,
            Area: ((double)sizeSelector(item) / totalSize) * totalArea
        )).ToList();

        LayoutRow(normalizedItems, 0, 0, viewportWidth, viewportHeight, result);
        return result;
    }

    private static void LayoutRow<T>(
        List<(T Item, double Area)> items,
        double x, double y,
        double width, double height,
        List<TreemapNode<T>> output) where T : class
    {
        if (items.Count == 0 || width <= 1 || height <= 1) return;

        if (items.Count == 1)
        {
            output.Add(new TreemapNode<T>(items[0].Item, x, y, width, height));
            return;
        }

        bool isHorizontal = width >= height;
        double sideLength = isHorizontal ? height : width;

        var currentRow = new List<(T Item, double Area)> { items[0] };
        double currentWorst = CalculateWorstAspectRatio(currentRow, sideLength);

        int i = 1;
        while (i < items.Count)
        {
            var testRow = new List<(T Item, double Area)>(currentRow) { items[i] };
            double testWorst = CalculateWorstAspectRatio(testRow, sideLength);

            if (testWorst <= currentWorst)
            {
                currentRow.Add(items[i]);
                currentWorst = testWorst;
                i++;
            }
            else
            {
                break;
            }
        }

        // Layout the current row along the side
        double rowArea = currentRow.Sum(r => r.Area);
        double rowThickness = rowArea / sideLength;

        if (rowThickness > 0)
        {
            double offset = 0;
            foreach (var elem in currentRow)
            {
                double elemLength = elem.Area / rowThickness;
                if (isHorizontal)
                {
                    output.Add(new TreemapNode<T>(elem.Item, x, y + offset, rowThickness, elemLength));
                }
                else
                {
                    output.Add(new TreemapNode<T>(elem.Item, x + offset, y, elemLength, rowThickness));
                }
                offset += elemLength;
            }

            // Recurse with the remaining rectangle and items
            var remainingItems = items.Skip(currentRow.Count).ToList();
            if (remainingItems.Count > 0)
            {
                if (isHorizontal)
                {
                    LayoutRow(remainingItems, x + rowThickness, y, width - rowThickness, height, output);
                }
                else
                {
                    LayoutRow(remainingItems, x, y + rowThickness, width, height - rowThickness, output);
                }
            }
        }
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
        var normalized = visible
            .Select(c => (Node: c, Area: ((double)c.SizeBytes / totalSize) * totalArea))
            .ToList();

        foreach (var rect in SquarifyRows(normalized, x, y, width, height))
        {
            result.Tiles.Add(new TreeTile
            {
                Node = rect.Node,
                X = rect.X,
                Y = rect.Y,
                Width = rect.Width,
                Height = rect.Height,
                Depth = depth + 1,
            });

            if (!rect.Node.IsFile &&
                !rect.Node.IsFoldedOther &&
                depth + 1 < maxDepth &&
                rect.Width >= minSubdivideWidth &&
                rect.Height >= minSubdivideHeight)
            {
                const double pad = 2.0;
                LayoutTreeChildren(
                    rect.Node,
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

    private static List<(DiskFolderNode Node, double X, double Y, double Width, double Height)> SquarifyRows(
        List<(DiskFolderNode Node, double Area)> items,
        double x,
        double y,
        double width,
        double height)
    {
        var output = new List<(DiskFolderNode, double, double, double, double)>();
        var remaining = new List<(DiskFolderNode Node, double Area)>(items);
        double rx = x, ry = y, rw = width, rh = height;

        while (remaining.Count > 0 && rw > 1 && rh > 1)
        {
            if (remaining.Count == 1)
            {
                output.Add((remaining[0].Node, rx, ry, rw, rh));
                break;
            }

            bool isHorizontal = rw >= rh;
            double sideLength = isHorizontal ? rh : rw;

            var row = new List<(DiskFolderNode Node, double Area)> { remaining[0] };
            double worst = CalculateWorstAspectRatioGeneric(row, sideLength);
            int i = 1;
            while (i < remaining.Count)
            {
                var testRow = new List<(DiskFolderNode Node, double Area)>(row) { remaining[i] };
                double testWorst = CalculateWorstAspectRatioGeneric(testRow, sideLength);
                if (testWorst <= worst)
                {
                    row.Add(remaining[i]);
                    worst = testWorst;
                    i++;
                }
                else
                {
                    break;
                }
            }

            double rowArea = row.Sum(r => r.Area);
            double thickness = rowArea / sideLength;
            if (thickness <= 0)
            {
                break;
            }

            double offset = 0;
            foreach (var elem in row)
            {
                double length = elem.Area / thickness;
                if (isHorizontal)
                {
                    output.Add((elem.Node, rx, ry + offset, thickness, length));
                }
                else
                {
                    output.Add((elem.Node, rx + offset, ry, length, thickness));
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

            remaining = remaining.Skip(row.Count).ToList();
        }

        return output;
    }

    private static double CalculateWorstAspectRatioGeneric(
        List<(DiskFolderNode Node, double Area)> row,
        double sideLength)
    {
        if (row.Count == 0 || sideLength <= 0)
        {
            return double.MaxValue;
        }

        double rowArea = row.Sum(r => r.Area);
        if (rowArea <= 0)
        {
            return double.MaxValue;
        }

        double sideSq = sideLength * sideLength;
        double maxArea = row.Max(r => r.Area);
        double minArea = row.Min(r => r.Area);
        return Math.Max((sideSq * maxArea) / (rowArea * rowArea), (rowArea * rowArea) / (sideSq * minArea));
    }

    private static double CalculateWorstAspectRatio<T>(List<(T Item, double Area)> row, double sideLength)
    {
        if (row.Count == 0 || sideLength <= 0) return double.MaxValue;

        double rowArea = row.Sum(r => r.Area);
        if (rowArea <= 0) return double.MaxValue;

        double sideLengthSq = sideLength * sideLength;
        double maxArea = row.Max(r => r.Area);
        double minArea = row.Min(r => r.Area);

        double ratio1 = (sideLengthSq * maxArea) / (rowArea * rowArea);
        double ratio2 = (rowArea * rowArea) / (sideLengthSq * minArea);

        return Math.Max(ratio1, ratio2);
    }
}
