using System.IO;
using WinTempCleaner.Models;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// Pins uninstall-command hardening: registry strings are split at the .exe boundary
/// (naive first-space split launched "C:\Program"), and only existing rooted
/// .exe/.msi targets may launch elevated. Also pins chkdsk drive validation.
/// </summary>
public class UninstallTargetValidationTests
{
    [Fact]
    public void Parse_QuotedPathWithSpaces()
    {
        Assert.True(InstalledAppService.TryParseUninstallCommand(
            "\"C:\\Program Files\\Vendor\\uninstall.exe\" /S /VERYSILENT", out string file, out string args));

        Assert.Equal(@"C:\Program Files\Vendor\uninstall.exe", file);
        Assert.Equal("/S /VERYSILENT", args);
    }

    [Fact]
    public void Parse_UnquotedPathWithSpaces_AnchorsOnExeExtension()
    {
        Assert.True(InstalledAppService.TryParseUninstallCommand(
            @"C:\Program Files\Vendor\uninstall.exe /S", out string file, out string args));

        Assert.Equal(@"C:\Program Files\Vendor\uninstall.exe", file);
        Assert.Equal("/S", args);
    }

    [Fact]
    public void Parse_MsiCommandLineStillSplitsAtFirstSpace()
    {
        Assert.True(InstalledAppService.TryParseUninstallCommand(
            @"MsiExec.exe /X{12345678-1234-1234-1234-123456789012}", out string file, out string args));

        Assert.Equal("MsiExec.exe", file);
        Assert.Contains("/X{12345678", args, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"\"")]
    public void Parse_UnusableCommand_ReturnsFalse(string cmd)
    {
        Assert.False(InstalledAppService.TryParseUninstallCommand(cmd, out _, out _));
    }

    [Fact]
    public void Launchable_ExistingRootedExe_True()
    {
        string exe = Path.Combine(Path.GetTempPath(), "deltempo-uninstall-probe-" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(exe, new byte[16]);
        try
        {
            Assert.True(InstalledAppService.IsLaunchableUninstallerTarget(exe));
        }
        finally
        {
            File.Delete(exe);
        }
    }

    [Fact]
    public void Launchable_RelativeMissingAndWrongExtension_False()
    {
        string txt = Path.Combine(Path.GetTempPath(), "deltempo-uninstall-probe-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllBytes(txt, new byte[16]);
        try
        {
            Assert.False(InstalledAppService.IsLaunchableUninstallerTarget(txt));
            Assert.False(InstalledAppService.IsLaunchableUninstallerTarget("uninstall.exe"));
            Assert.False(InstalledAppService.IsLaunchableUninstallerTarget(@"C:\does\not\exist\uninstall.exe"));
            Assert.False(InstalledAppService.IsLaunchableUninstallerTarget("https://evil.example/uninstall.exe"));
            Assert.False(InstalledAppService.IsLaunchableUninstallerTarget(null));
        }
        finally
        {
            File.Delete(txt);
        }
    }

    [Theory]
    [InlineData("C: /f")]
    [InlineData(@"\\evil\share")]
    [InlineData("C: /scan /x")]
    [InlineData("")]
    public async Task Chkdsk_InvalidDrive_IsRejectedWithoutLaunching(string drive)
    {
        var result = await SystemRepairService.RunChkdskScanAsync(drive, ct: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Contains("Invalid drive", result.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }
}
