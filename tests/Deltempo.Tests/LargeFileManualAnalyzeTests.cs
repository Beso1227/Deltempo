using System;
using System.IO;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// The explicit "Analyze with AI" button means ALL large files, while the post-scan
/// auto-query keeps its narrower SelectAnalyzeTargets rule. Both shells must also say
/// which provider/model Settings actually selected.
/// </summary>
public class LargeFileManualAnalyzeTests
{
    [Fact]
    public void WpfManualAnalyze_UsesAllFilesAndReportsConfiguredModel()
    {
        string code = Read("src", "Deltempo.App.Wpf", "MainWindow.Settings.cs");

        int handler = code.IndexOf("AskAiSelectedLargeFiles_Click", StringComparison.Ordinal);
        Assert.True(handler >= 0);
        string body = code.Substring(handler, Math.Min(1600, code.Length - handler));
        Assert.Contains("var selected = _largeFiles.ToList();", body);
        Assert.Contains("GetConfiguredAiLabel()", code);
    }

    [Fact]
    public void TabEntry_ScansOnceWithoutComboEventCancellingIt()
    {
        string shell = Read("src", "Deltempo.App.Wpf", "MainWindow.xaml.cs");
        string files = Read("src", "Deltempo.App.Wpf", "MainWindow.LargeFiles.cs");

        Assert.Contains("_suppressLargeFileFilterChange = true;", shell);
        Assert.Contains("if (_suppressLargeFileFilterChange) return;", files);
        Assert.Contains("if (_isLargeFileScanRunning) return;", files);
        Assert.DoesNotContain("_largeFileScanCts?.Cancel();\n            return;", files);
    }

    private static string Read(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "deltempo.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(new[] { dir!.FullName }.Concat(parts).ToArray()));
    }
}
