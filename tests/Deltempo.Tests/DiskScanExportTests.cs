using System;
using System.Linq;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class DiskScanExportTests
{
    private static FolderScanSnapshot Sample()
    {
        var snapshot = new FolderScanSnapshot
        {
            RootPath = @"C:\data",
            CreatedUtc = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc),
        };
        snapshot.Entries.Add(new FolderScanEntry
        {
            RelativePath = "docs\\a.txt",
            SizeBytes = 100,
            LastWriteUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            LastAccessUtc = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc),
        });
        snapshot.Entries.Add(new FolderScanEntry
        {
            RelativePath = "media\\big movie.mp4",
            SizeBytes = 5_000_000,
            LastWriteUtc = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            LastAccessUtc = new DateTime(2026, 6, 2, 0, 0, 0, DateTimeKind.Utc),
        });
        return snapshot;
    }

    [Fact]
    public void ToCsv_WritesHeaderAndRowsSorted()
    {
        string csv = DiskScanExportService.ToCsv(Sample());
        string[] lines = csv.TrimEnd().Split('\n').Select(l => l.TrimEnd('\r')).ToArray();

        Assert.Equal("RelativePath,SizeBytes,LastWriteUtc,LastAccessUtc", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.Contains("docs\\a.txt,100,", lines[1]);
        Assert.Contains("media\\big movie.mp4,5000000,", lines[2]);
    }

    [Fact]
    public void ToCsv_QuotesFieldsWithCommasAndQuotes()
    {
        var snapshot = Sample();
        snapshot.Entries.Add(new FolderScanEntry { RelativePath = "odd,\"name\".txt", SizeBytes = 1 });

        string csv = DiskScanExportService.ToCsv(snapshot);

        Assert.Contains("\"odd,\"\"name\"\".txt\",1,", csv);
    }

    [Fact]
    public void ToSvg_ContainsChartRectsAndTotals()
    {
        string svg = DiskScanExportService.ToSvgTreemap(Sample());

        Assert.Contains("<svg", svg);
        Assert.Contains("</svg>", svg);
        Assert.Contains("<rect", svg);
        Assert.Contains("C:\\data", svg);
        Assert.Equal(svg, DiskScanExportService.ToSvgTreemap(Sample()));
    }

    [Fact]
    public void ToSvg_EscapesXmlSpecialsInNames()
    {
        var snapshot = Sample();
        snapshot.Entries.Add(new FolderScanEntry { RelativePath = "docs\\a&b<c>.txt", SizeBytes = 9_999_999 });

        string svg = DiskScanExportService.ToSvgTreemap(snapshot);

        Assert.Contains("a&amp;b&lt;c&gt;.txt", svg);
        Assert.DoesNotContain("a&b<c>", svg);
    }

    [Fact]
    public void ToSvg_EmptySnapshotStillProducesValidShell()
    {
        var snapshot = new FolderScanSnapshot { RootPath = @"C:\empty" };

        string svg = DiskScanExportService.ToSvgTreemap(snapshot);

        Assert.Contains("<svg", svg);
        Assert.Contains("</svg>", svg);
        Assert.Contains("0 B", svg);
    }
}
