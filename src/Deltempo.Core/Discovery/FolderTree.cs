using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WinTempCleaner.Services;

namespace WinTempCleaner.Core.Discovery;

/// <summary>
/// One node of a folder tree built from a scan snapshot. Folder sizes
/// and file counts are aggregates over every descendant; the newest
/// descendant timestamp wins. Folded "Other" nodes keep the exact
/// counts they represent so a folded map never understates totals.
/// </summary>
public sealed class DiskFolderNode
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Path relative to the scanned root ("" for the root itself).</summary>
    public string RelativePath { get; set; } = string.Empty;

    public string FullPath { get; set; } = string.Empty;
    public bool IsFile { get; set; }

    /// <summary>True for the synthetic bucket created by folding.</summary>
    public bool IsFoldedOther { get; set; }

    /// <summary>How many original child nodes a folded bucket represents.</summary>
    public int FoldedItemCount { get; set; }

    public long SizeBytes { get; set; }
    public int FileCount { get; set; }
    public DateTime LastWriteUtc { get; set; }
    public DateTime LastAccessUtc { get; set; }
    public List<DiskFolderNode> Children { get; set; } = new();

    public DiskFolderNode? FindChild(string name)
    {
        return Children.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Builds a folder hierarchy from flat snapshot entries. Entries that
/// would escape the root (".." segments) are dropped, never followed.
/// </summary>
public static class FolderTreeBuilder
{
    public static DiskFolderNode BuildTree(string rootPath, IReadOnlyList<FolderScanEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        string fullRoot = Path.GetFullPath(rootPath);
        var root = new DiskFolderNode
        {
            Name = Path.GetFileName(fullRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
            RelativePath = string.Empty,
            FullPath = fullRoot,
        };

        foreach (var entry in entries)
        {
            string relative = entry.RelativePath.Replace('/', Path.DirectorySeparatorChar);
            string[] parts = relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts.Any(p => p == ".."))
            {
                continue;
            }

            var current = root;
            string accumulated = string.Empty;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                accumulated = accumulated.Length == 0 ? parts[i] : accumulated + Path.DirectorySeparatorChar + parts[i];
                var child = current.FindChild(parts[i]);
                if (child == null)
                {
                    child = new DiskFolderNode
                    {
                        Name = parts[i],
                        RelativePath = accumulated,
                        FullPath = Path.Combine(fullRoot, accumulated),
                    };
                    current.Children.Add(child);
                }

                current = child;
            }

            string fileRelative = parts.Length == 1 ? parts[0] : string.Join(Path.DirectorySeparatorChar, parts);
            current.Children.Add(new DiskFolderNode
            {
                Name = parts[^1],
                RelativePath = fileRelative,
                FullPath = Path.Combine(fullRoot, fileRelative),
                IsFile = true,
                SizeBytes = entry.SizeBytes,
                FileCount = 1,
                LastWriteUtc = entry.LastWriteUtc,
                LastAccessUtc = entry.LastAccessUtc,
            });
        }

        ComputeAggregates(root);
        return root;
    }

    private static void ComputeAggregates(DiskFolderNode node)
    {
        // Children are sorted largest-first once aggregates are known, so
        // tiles and lists always read in the same order.
        foreach (var child in node.Children)
        {
            ComputeAggregates(child);
        }

        if (node.IsFile)
        {
            return;
        }

        node.SizeBytes = node.Children.Sum(c => c.SizeBytes);
        node.FileCount = node.Children.Sum(c => c.FileCount);
        node.LastWriteUtc = node.Children.Count == 0 ? default : node.Children.Max(c => c.LastWriteUtc);
        node.LastAccessUtc = node.Children.Count == 0 ? default : node.Children.Max(c => c.LastAccessUtc);
        node.Children.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
    }

    /// <summary>
    /// Caps each folder at <paramref name="maxChildren"/> visible children:
    /// the largest stay, the tail folds into one "Other" bucket carrying
    /// the exact folded node count and summed size — the map shows fewer
    /// tiles but never smaller totals.
    /// </summary>
    public static void FoldChildren(DiskFolderNode node, int maxChildren)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.IsFile)
        {
            return;
        }

        if (node.Children.Count > maxChildren && maxChildren >= 2)
        {
            var kept = node.Children.Take(maxChildren - 1).ToList();
            var folded = node.Children.Skip(maxChildren - 1).ToList();
            var other = new DiskFolderNode
            {
                Name = "Other",
                RelativePath = (node.RelativePath.Length == 0 ? string.Empty : node.RelativePath + Path.DirectorySeparatorChar) + "Other",
                FullPath = node.FullPath,
                IsFoldedOther = true,
                FoldedItemCount = folded.Count,
                SizeBytes = folded.Sum(c => c.SizeBytes),
                FileCount = folded.Sum(c => c.FileCount),
                LastWriteUtc = folded.Count == 0 ? default : folded.Max(c => c.LastWriteUtc),
                LastAccessUtc = folded.Count == 0 ? default : folded.Max(c => c.LastWriteUtc),
            };
            kept.Add(other);
            kept.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
            node.Children = kept;
        }

        foreach (var child in node.Children)
        {
            if (!child.IsFoldedOther)
            {
                FoldChildren(child, maxChildren);
            }
        }
    }
}

/// <summary>One positioned tile of a hierarchical treemap layout.</summary>
public sealed class TreeTile
{
    public DiskFolderNode Node { get; set; } = new();
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public int Depth { get; set; }
}

/// <summary>Layout output plus the honest count of items given no tile.</summary>
public sealed class TreeLayoutResult
{
    public List<TreeTile> Tiles { get; set; } = new();
    public int OmittedItemCount { get; set; }
}
