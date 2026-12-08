using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using WinTempCleaner.Core.Discovery;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

/// <summary>
/// Exports a folder snapshot as data (CSV) or as a self-contained
/// chart (SVG). Both are pure functions of the snapshot: no clock,
/// no filesystem, fully deterministic for a given scan.
/// </summary>
public static class DiskScanExportService
{
    public static string ToCsv(FolderScanSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var builder = new StringBuilder();
        builder.AppendLine("RelativePath,SizeBytes,LastWriteUtc,LastAccessUtc");
        foreach (var entry in snapshot.Entries.OrderBy(e => e.RelativePath, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append(CsvField(entry.RelativePath));
            builder.Append(',');
            builder.Append(entry.SizeBytes.ToString(CultureInfo.InvariantCulture));
            builder.Append(',');
            builder.Append(entry.LastWriteUtc.ToString("O", CultureInfo.InvariantCulture));
            builder.Append(',');
            builder.Append(entry.LastAccessUtc.ToString("O", CultureInfo.InvariantCulture));
            builder.AppendLine();
        }

        return builder.ToString();
    }

    public static string ToSvgTreemap(FolderScanSnapshot snapshot, double width = 1200, double height = 800)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var root = FolderTreeBuilder.BuildTree(snapshot.RootPath, snapshot.Entries);
        var layout = TreemapLayoutEngine.CalculateTreeLayout(root, 0, 0, width, height, maxDepth: 3);

        var builder = new StringBuilder();
        builder.AppendLine($"""<svg xmlns="http://www.w3.org/2000/svg" width="{width.ToString("0", CultureInfo.InvariantCulture)}" height="{height.ToString("0", CultureInfo.InvariantCulture)}" viewBox="0 0 {width.ToString("0", CultureInfo.InvariantCulture)} {height.ToString("0", CultureInfo.InvariantCulture)}">""");
        builder.AppendLine("""<rect width="100%" height="100%" fill="#0B0F14"/>""");
        string title = XmlEscape($"{snapshot.RootPath} — {TargetFolderInfo.FormatBytes(snapshot.Entries.Sum(e => e.SizeBytes))} ({snapshot.Entries.Count} files)");
        builder.AppendLine($"""<text x="12" y="22" font-family="Segoe UI, sans-serif" font-size="15" fill="#F8FAFC">{title}</text>""");

        double inset = 30;
        foreach (var tile in layout.Tiles)
        {
            double x = inset + tile.X;
            double y = inset + tile.Y;
            double w = Math.Max(0, tile.Width - 2);
            double h = Math.Max(0, tile.Height - 2);
            if (w <= 0 || h <= 0)
            {
                continue;
            }

            var (fill, stroke) = PaletteFor(tile.Node);
            builder.AppendLine(
                $"""<rect x="{Fmt(x)}" y="{Fmt(y)}" width="{Fmt(w)}" height="{Fmt(h)}" fill="{fill}" stroke="{stroke}" stroke-width="1" rx="4"/>""");

            if (w >= 70 && h >= 30)
            {
                string label = XmlEscape(tile.Node.IsFoldedOther
                    ? $"{tile.Node.Name} ({tile.Node.FoldedItemCount})"
                    : tile.Node.Name);
                builder.AppendLine(
                    $"""<text x="{Fmt(x + 6)}" y="{Fmt(y + 16)}" font-family="Segoe UI, sans-serif" font-size="11" fill="#F8FAFC">{label}</text>""");
                if (h >= 50)
                {
                    builder.AppendLine(
                        $"""<text x="{Fmt(x + 6)}" y="{Fmt(y + 32)}" font-family="Segoe UI, sans-serif" font-size="10" fill="#94A3B8">{XmlEscape(TargetFolderInfo.FormatBytes(tile.Node.SizeBytes))}</text>""");
                }
            }
        }

        builder.AppendLine("</svg>");
        return builder.ToString();
    }

    private static string CsvField(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        return value;
    }

    private static string XmlEscape(string value)
    {
        return value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&apos;");
    }

    private static string Fmt(double value)
    {
        return value.ToString("0.0", CultureInfo.InvariantCulture);
    }

    private static (string Fill, string Stroke) PaletteFor(DiskFolderNode node)
    {
        if (node.IsFoldedOther)
        {
            return ("#171310", "#8A6D3B");
        }

        if (!node.IsFile)
        {
            return ("#0D1B26", "#2E7D8C");
        }

        return Path.GetExtension(node.Name).ToLowerInvariant() switch
        {
            ".mp4" or ".mkv" or ".avi" or ".mov" or ".wmv" or ".webm" => ("#21152E", "#8B5CF6"),
            ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".webp" or ".heic" => ("#2A2111", "#D9A441"),
            ".mp3" or ".wav" or ".flac" or ".aac" or ".ogg" => ("#2E1522", "#DB2777"),
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".iso" => ("#2A1E11", "#EA8C3C"),
            ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt" => ("#12233D", "#4F83CC"),
            ".exe" or ".msi" or ".dll" or ".sys" => ("#2A1114", "#D64550"),
            ".cs" or ".ts" or ".js" or ".py" or ".json" or ".cpp" or ".h" => ("#12291C", "#3FA46A"),
            _ => ("#151A21", "#54677D"),
        };
    }
}
