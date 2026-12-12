using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class NearDuplicateImageTests : IDisposable
{
    private readonly string _sandboxDir;

    public NearDuplicateImageTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_NearDup_" + Guid.NewGuid().ToString("N"));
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

    /// <summary>Writes a 64x64 24bpp BMP whose pixel value is produced by the callback.</summary>
    private string WriteBmp(string name, Func<int, int, byte> grayValue)
    {
        const int width = 64;
        const int height = 64;
        string path = Path.Combine(_sandboxDir, name);
        int rowBytes = width * 3;
        int imageSize = rowBytes * height;

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)'B');
        writer.Write((byte)'M');
        writer.Write(54 + imageSize);
        writer.Write((short)0);
        writer.Write((short)0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(width);
        writer.Write(height);
        writer.Write((short)1);
        writer.Write((short)24);
        writer.Write(0);
        writer.Write(imageSize);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);

        for (int y = height - 1; y >= 0; y--)
        {
            for (int x = 0; x < width; x++)
            {
                byte v = grayValue(x, y);
                writer.Write(v);
                writer.Write(v);
                writer.Write(v);
            }
        }

        return path;
    }

    private string WriteGradient(string name)
    {
        return WriteBmp(name, (x, y) => (byte)(x * 4));
    }

    [Fact]
    public void ComputeDHash_IdenticalImagesHashIdentically()
    {
        string a = WriteGradient("a.bmp");
        string b = WriteGradient("b.bmp");

        ulong? hashA = NearDuplicateImageService.ComputeDHash(a);
        ulong? hashB = NearDuplicateImageService.ComputeDHash(b);

        Assert.NotNull(hashA);
        Assert.Equal(hashA, hashB);
        Assert.Equal(0, NearDuplicateImageService.HammingDistance(hashA!.Value, hashB!.Value));
    }

    [Fact]
    public void ComputeDHash_InvertedGradientIsMaximallyDifferent()
    {
        string normal = WriteGradient("normal.bmp");
        string inverted = WriteBmp("inverted.bmp", (x, y) => (byte)(255 - (x * 4)));

        ulong hashNormal = NearDuplicateImageService.ComputeDHash(normal)!.Value;
        ulong hashInverted = NearDuplicateImageService.ComputeDHash(inverted)!.Value;

        Assert.True(
            NearDuplicateImageService.HammingDistance(hashNormal, hashInverted) > 32,
            "A fully inverted gradient must be far from the original.");
    }

    [Fact]
    public void HammingDistance_CountsDifferingBits()
    {
        Assert.Equal(0, NearDuplicateImageService.HammingDistance(0b1010UL, 0b1010UL));
        Assert.Equal(4, NearDuplicateImageService.HammingDistance(0b1111UL, 0b0000UL));
        Assert.Equal(1, NearDuplicateImageService.HammingDistance(ulong.MaxValue, ulong.MaxValue ^ 0x10UL));
    }

    [Fact]
    public async Task FindNearDuplicates_GroupsIdenticalAndSlightlyEditedCopies()
    {
        string original = WriteGradient("original.bmp");
        string edited = WriteBmp("edited.bmp", (x, y) =>
        {
            // A few scattered bright pixels: perceptually the same picture.
            bool speck = x % 13 == 0 && y % 17 == 0;
            return speck ? (byte)255 : (byte)(x * 4);
        });
        string different = WriteBmp("different.bmp", (x, y) => (byte)(255 - (x * 4)));

        var groups = await NearDuplicateImageService.FindNearDuplicatesAsync(
            new[] { original, edited, different }, cancellationToken: TestContext.Current.CancellationToken);

        var only = Assert.Single(groups);
        Assert.Contains(only.Files, f => f.FilePath == original);
        Assert.Contains(only.Files, f => f.FilePath == edited);
        Assert.DoesNotContain(only.Files, f => f.FilePath == different);
    }

    [Fact]
    public void ComputeDHash_CorruptImageFileReturnsNullInsteadOfThrowing()
    {
        string fake = Path.Combine(_sandboxDir, "fake.jpg");
        File.WriteAllText(fake, "this is not an image");

        Assert.Null(NearDuplicateImageService.ComputeDHash(fake));
    }

    [Fact]
    public async Task FindNearDuplicates_SkipsUndecodableAndEmptyFiles()
    {
        string fake = Path.Combine(_sandboxDir, "fake.jpg");
        File.WriteAllText(fake, "this is not an image");
        string empty = Path.Combine(_sandboxDir, "empty.png");
        File.WriteAllBytes(empty, Array.Empty<byte>());

        var groups = await NearDuplicateImageService.FindNearDuplicatesAsync(new[] { fake, empty }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(groups);
    }
}
