using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class VolumeAccountingTests : IDisposable
{
    private readonly string _sandboxDir;

    public VolumeAccountingTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_VolAcct_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandboxDir);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            if (Directory.Exists(_sandboxDir))
            {
                Directory.Delete(_sandboxDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort sandbox cleanup.
        }
    }

    [Fact]
    public void BuildStatement_BalancesWithNamedUnaccountedGap()
    {
        var statement = VolumeAccountingService.BuildStatement(
            @"C:\", totalBytes: 1000, freeBytes: 200,
            new[]
            {
                new VolumeAccountingLine { Name = "Files", Bytes = 300 },
                new VolumeAccountingLine { Name = "Component store", Bytes = 5000, CountedInBalance = false },
            });

        Assert.Equal(800, statement.UsedBytes);
        Assert.Equal(500, statement.UnaccountedBytes);
        Assert.True(statement.Balances);
        Assert.False(statement.HasNegativeGap);
    }

    [Fact]
    public void BuildStatement_UnknownLineIsNeverCountedAsZero()
    {
        var statement = VolumeAccountingService.BuildStatement(
            @"C:\", totalBytes: 1000, freeBytes: 0,
            new[]
            {
                new VolumeAccountingLine { Name = "Files", Bytes = null },
                new VolumeAccountingLine { Name = "Kernel files", Bytes = 100 },
            });

        Assert.Equal(900, statement.UnaccountedBytes);
        Assert.True(statement.Balances);
        Assert.Contains(statement.Lines, l => l.Name == "Files" && l.Bytes == null);
    }

    [Fact]
    public void BuildStatement_NegativeGapIsFlaggedNotHidden()
    {
        var statement = VolumeAccountingService.BuildStatement(
            @"C:\", totalBytes: 1000, freeBytes: 900,
            new[] { new VolumeAccountingLine { Name = "Files", Bytes = 500 } });

        Assert.Equal(-400, statement.UnaccountedBytes);
        Assert.True(statement.HasNegativeGap);
        Assert.Contains("overlap", statement.Lines[^1].Note, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProbeVolume_ReportsSuppliedScanAndBalances()
    {
        var entries = new List<FolderScanEntry>
        {
            new() { RelativePath = "a.bin", SizeBytes = 5000 },
        };

        var statement = VolumeAccountingService.ProbeVolume(_sandboxDir, entries);

        var filesLine = statement.Lines.First(l => l.Name == "Files the scan walked");
        Assert.Equal(5000, filesLine.Bytes);
        Assert.True(statement.Balances);
        Assert.Contains(statement.Lines, l => l.Name.StartsWith("Unaccounted", StringComparison.Ordinal));
    }

    [Fact]
    public void FormatReceipt_ShowsUnknownExplicitly()
    {
        var statement = VolumeAccountingService.BuildStatement(
            @"C:\", totalBytes: 2048, freeBytes: 1024,
            new[] { new VolumeAccountingLine { Name = "Files", Bytes = null } });

        string receipt = VolumeAccountingService.FormatReceipt(statement);

        Assert.Contains("unknown", receipt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Unaccounted", receipt, StringComparison.Ordinal);
    }
}
