using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class MisplacedCredentialTests : IDisposable
{
    private readonly string _sandboxDir;

    public MisplacedCredentialTests()
    {
        _sandboxDir = Path.Combine(Path.GetTempPath(), "Deltempo_Creds_" + Guid.NewGuid().ToString("N"));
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

    private static FolderScanSnapshot SnapshotWith(params string[] relativePaths)
    {
        var snapshot = new FolderScanSnapshot { RootPath = @"C:\Users\test" };
        foreach (string rel in relativePaths)
        {
            snapshot.Entries.Add(new FolderScanEntry { RelativePath = rel, SizeBytes = 10 });
        }

        return snapshot;
    }

    [Fact]
    public void FindMisplaced_FlagsCredentialsOutsideTheirHomeOnly()
    {
        var snapshot = SnapshotWith(
            ".ssh\\id_rsa",
            "Downloads\\id_rsa",
            "projects\\app\\.env",
            "certs\\server.pfx",
            "notes.txt",
            ".aws\\credentials.pem",
            "Windows\\System32\\cert.pem");

        var found = MisplacedCredentialService.FindMisplaced(snapshot);

        Assert.Equal(3, found.Count);
        Assert.Contains(found, f => f.RelativePath == "Downloads\\id_rsa");
        Assert.Contains(found, f => f.RelativePath == "projects\\app\\.env");
        Assert.Contains(found, f => f.RelativePath == "certs\\server.pfx");
        Assert.DoesNotContain(found, f => f.RelativePath.Contains(".ssh"));
        Assert.DoesNotContain(found, f => f.RelativePath.Contains("Windows"));
    }

    [Fact]
    public void IsCredentialFileName_MatchesNamesAndExtensions()
    {
        Assert.True(MisplacedCredentialService.IsCredentialFileName("id_ed25519"));
        Assert.True(MisplacedCredentialService.IsCredentialFileName(".env"));
        Assert.True(MisplacedCredentialService.IsCredentialFileName("key.PEM"));
        Assert.True(MisplacedCredentialService.IsCredentialFileName("client.p12"));
        Assert.False(MisplacedCredentialService.IsCredentialFileName("readme.md"));
        Assert.False(MisplacedCredentialService.IsCredentialFileName("photo.jpg"));
    }

    [Fact]
    public void MoveToHome_RenamesIntoTheHomeFolder()
    {
        string downloads = Path.Combine(_sandboxDir, "Downloads");
        string home = Path.Combine(_sandboxDir, "home", ".ssh");
        Directory.CreateDirectory(downloads);
        string source = Path.Combine(downloads, "id_rsa");
        File.WriteAllText(source, "not-a-real-key");

        var result = MisplacedCredentialService.MoveToHome(source, _sandboxDir, home);

        Assert.True(result.Success, result.Detail);
        Assert.False(File.Exists(source));
        Assert.Equal(Path.Combine(home, "id_rsa"), result.DestinationPath);
        Assert.True(File.Exists(result.DestinationPath));
    }

    [Fact]
    public void MoveToHome_RefusesToOverwriteAnExistingDestination()
    {
        string downloads = Path.Combine(_sandboxDir, "Downloads");
        string home = Path.Combine(_sandboxDir, "home", ".ssh");
        Directory.CreateDirectory(downloads);
        Directory.CreateDirectory(home);
        string source = Path.Combine(downloads, "id_rsa");
        File.WriteAllText(source, "incoming");
        File.WriteAllText(Path.Combine(home, "id_rsa"), "existing");

        var result = MisplacedCredentialService.MoveToHome(source, _sandboxDir, home);

        Assert.False(result.Success);
        Assert.True(File.Exists(source));
        Assert.Equal("existing", File.ReadAllText(Path.Combine(home, "id_rsa")));
    }

    [Fact]
    public void MoveToHome_RefusesSourceOutsideTheScannedRoot()
    {
        string outside = Path.Combine(Path.GetTempPath(), "Deltempo_CredsOutside_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            string source = Path.Combine(outside, "id_rsa");
            File.WriteAllText(source, "x");
            string home = Path.Combine(_sandboxDir, "home", ".ssh");

            var result = MisplacedCredentialService.MoveToHome(source, _sandboxDir, home);

            Assert.False(result.Success);
            Assert.Contains("outside", result.Detail, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(source));
        }
        finally
        {
            try { Directory.Delete(outside, recursive: true); } catch { /* best effort */ }
        }
    }
}
