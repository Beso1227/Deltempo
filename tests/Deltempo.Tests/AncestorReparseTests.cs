using System.Diagnostics;
using System.IO;
using WinTempCleaner.Core.Safety;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins ancestor-junction refusal: a real file reached THROUGH a junction ancestor
/// must not pass lexical gates (ForceDeleteGate, reboot scheduling) whose checks only
/// ever looked at the leaf. The main cleanup executor already walked ancestors; the
/// force-delete and reboot paths did not.
/// </summary>
public class AncestorReparseTests : IDisposable
{
    private readonly string _sandbox;
    private readonly string _targetDir;
    private readonly string _junction;
    private readonly string _fileThroughLink;
    private readonly string _fileDirect;

    public AncestorReparseTests()
    {
        _sandbox = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Deltempo_AncestorTests_" + Guid.NewGuid().ToString("N"));
        _targetDir = Path.Combine(_sandbox, "target");
        _junction = Path.Combine(_sandbox, "link");
        Directory.CreateDirectory(_targetDir);
        _fileDirect = Path.Combine(_targetDir, "payload.bin");
        File.WriteAllText(_fileDirect, "payload");
        _fileThroughLink = Path.Combine(_junction, "payload.bin");

        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c mklink /J \"{_junction}\" \"{_targetDir}\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var proc = Process.Start(psi)!;
        proc.StandardOutput.ReadToEnd();
        proc.StandardError.ReadToEnd();
        proc.WaitForExit(15000);
        Assert.True(Directory.Exists(_junction), "mklink /J failed in this environment.");
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try { Directory.Delete(_junction); } catch { }
        try { Directory.Delete(_sandbox, recursive: true); } catch { }
    }

    [Fact]
    public void HasReparseAncestorComponent_FileUnderJunction_True()
    {
        Assert.True(PathSecurity.HasReparseAncestorComponent(_fileThroughLink));
        Assert.False(PathSecurity.HasReparseAncestorComponent(_fileDirect));
    }

    [Fact]
    public void ForceDeleteGate_FileUnderJunction_IsAbsoluteBlock()
    {
        var decision = ForceDeleteGate.Evaluate(_fileThroughLink);

        Assert.Equal(ForceDeleteTier.AbsoluteBlock, decision.Tier);
        Assert.Contains("junction", decision.Rationale, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ScheduleRebootDeletion_FileUnderJunction_Refused()
    {
        bool scheduled = RestartManagerService.ScheduleRebootDeletion(_fileThroughLink);

        Assert.False(scheduled);
        Assert.True(File.Exists(_fileDirect));
    }
}
