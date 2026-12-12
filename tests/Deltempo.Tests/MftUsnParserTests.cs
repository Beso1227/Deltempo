using System.IO;
using System.Text;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins the FSCTL_ENUM_USN_DATA wire parser against synthetic packed buffers built
/// to the empirically verified USN_RECORD_V2 layout (60-byte header, records after
/// an 8-byte next-start qword). Turbo scan never worked before: offset 16 start,
/// 0..MaxValue USN bounds (instant EOF), start FRN 0 (also EOF), and a UNC volume
/// path - the normal-walk fallback hid all of it.
/// </summary>
public class MftUsnParserTests
{
    // Empirically verified 60-byte packed header (no Length WORD):
    // RecordLength@0, Major@4, Minor@6, FRN@8, ParentFRN@16, Usn@24, TimeStamp@32,
    // Reason@40, SourceInfo@44, SecurityId@48, FileAttributes@52, NameLength@56, NameOffset@58.
    private const int HeaderSize = 60;

    private static byte[] BuildRecord(
        ulong frn, ulong parentFrn, long fileTime, uint reason, uint attributes,
        string name, ushort majorVersion = 2)
    {
        byte[] nameBytes = Encoding.Unicode.GetBytes(name);
        int recordLength = (HeaderSize + nameBytes.Length + 7) & ~7;
        var buf = new byte[recordLength];

        BitConverter.TryWriteBytes(buf.AsSpan(0), (uint)recordLength);
        BitConverter.TryWriteBytes(buf.AsSpan(4), majorVersion);
        BitConverter.TryWriteBytes(buf.AsSpan(6), (ushort)0);
        BitConverter.TryWriteBytes(buf.AsSpan(8), frn);
        BitConverter.TryWriteBytes(buf.AsSpan(16), parentFrn);
        BitConverter.TryWriteBytes(buf.AsSpan(24), (ulong)777); // Usn
        BitConverter.TryWriteBytes(buf.AsSpan(32), fileTime);
        BitConverter.TryWriteBytes(buf.AsSpan(40), reason);
        BitConverter.TryWriteBytes(buf.AsSpan(44), 0u); // SourceInfo
        BitConverter.TryWriteBytes(buf.AsSpan(48), 0u); // SecurityId
        BitConverter.TryWriteBytes(buf.AsSpan(52), attributes);
        BitConverter.TryWriteBytes(buf.AsSpan(56), (ushort)nameBytes.Length);
        BitConverter.TryWriteBytes(buf.AsSpan(58), (ushort)HeaderSize);
        nameBytes.CopyTo(buf.AsSpan(HeaderSize));
        return buf;
    }

    private static byte[] BuildChunk(ulong nextStart, params byte[][] records)
    {
        using var ms = new MemoryStream();
        ms.Write(BitConverter.GetBytes(nextStart));
        foreach (byte[] r in records)
        {
            ms.Write(r);
        }

        return ms.ToArray();
    }

    [Fact]
    public void ParseUsnChunk_ReadsPackedV2RecordsAfterEightByteHeader()
    {
        long stamp = DateTime.UtcNow.ToFileTimeUtc();
        byte[] chunk = BuildChunk(999,
            BuildRecord(frn: 100, parentFrn: 5, fileTime: stamp, reason: 0, attributes: 0x20, name: "file.txt"),
            BuildRecord(frn: 101, parentFrn: 100, fileTime: stamp, reason: 0, attributes: 0x10, name: "subdir"));

        var (nextStart, records) = MftEnumerationService.ParseUsnChunk(chunk);

        Assert.Equal(999ul, nextStart);
        Assert.Equal(2, records.Count);

        Assert.Equal(100ul, records[0].FileReferenceNumber);
        Assert.Equal(5ul, records[0].ParentFileReferenceNumber);
        Assert.Equal(stamp, records[0].TimeStamp);
        Assert.Equal("file.txt", records[0].Name);
        Assert.Equal(0x20u, records[0].FileAttributes);

        Assert.Equal(101ul, records[1].FileReferenceNumber);
        Assert.Equal("subdir", records[1].Name);
        Assert.Equal(0x10u, records[1].FileAttributes);
    }

    [Fact]
    public void ParseUsnChunk_SkipsNonV2RecordsByLength()
    {
        byte[] chunk = BuildChunk(1,
            BuildRecord(frn: 1, parentFrn: 0, fileTime: 0, reason: 0, attributes: 0, name: "future.bin", majorVersion: 3),
            BuildRecord(frn: 2, parentFrn: 0, fileTime: 0, reason: 0, attributes: 0, name: "real.bin"));

        var (_, records) = MftEnumerationService.ParseUsnChunk(chunk);

        var only = Assert.Single(records);
        Assert.Equal(2ul, only.FileReferenceNumber);
        Assert.Equal("real.bin", only.Name);
    }

    [Fact]
    public void ParseUsnChunk_TruncatedOrGarbage_StopsCleanly()
    {
        Assert.Empty(MftEnumerationService.ParseUsnChunk(ReadOnlySpan<byte>.Empty).Records);
        Assert.Empty(MftEnumerationService.ParseUsnChunk(new byte[] { 1, 2, 3 }).Records);

        // RecordLength running past the chunk: stop, do not read out of bounds.
        byte[] chunk = BuildChunk(5, BuildRecord(1, 0, 0, 0, 0, "x.bin"));
        byte[] truncated = chunk[..^10];
        var (_, records) = MftEnumerationService.ParseUsnChunk(truncated);
        Assert.Empty(records);
    }

    [Fact]
    public void ParseUsnChunk_ZeroRecordLength_StopsInsteadOfLooping()
    {
        byte[] chunk = BuildChunk(5, new byte[64]);
        var (_, records) = MftEnumerationService.ParseUsnChunk(chunk);
        Assert.Empty(records);
    }
}
