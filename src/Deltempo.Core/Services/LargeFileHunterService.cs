using System.ComponentModel;
using System.Collections.Frozen;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;

namespace WinTempCleaner.Services;

public class LargeFileInfo : INotifyPropertyChanged
{
    private bool _isSelected;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
            }
        }
    }

    public string FilePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string FormattedSize => TargetFolderInfo.FormatBytes(SizeBytes);
    public string Category { get; set; } = "Other";
    public string CategoryIcon { get; set; } = "\uE8A5";
    public DateTime LastModified { get; set; }
    public string FormattedDate => LastModified.ToString("yyyy-MM-dd HH:mm");
    public string DirectoryPath => Path.GetDirectoryName(FilePath) ?? "";
    public string DriveLetter => !string.IsNullOrEmpty(FilePath) && FilePath.Length >= 2 && FilePath[1] == ':' ? FilePath[..2].ToUpperInvariant() : "C:";

    // Deterministic & AI Safety Properties
    private int _safetyScore = 0;
    public int SafetyScore { get => _safetyScore; set { _safetyScore = value; OnPropertyChanged(); } }
    private int _reclaimScore = -1;
    /// <summary>Advisory reclaim ranking 0–100, or -1 when nothing was measured. Sorting aid only; never gates deletion.</summary>
    public int ReclaimScore { get => _reclaimScore; set { _reclaimScore = value; OnPropertyChanged(); } }
    public int AiSafetyScore { get => SafetyScore; set => SafetyScore = value; }
    public SafetyRiskTier SafetyTier { get; set; } = SafetyRiskTier.Protected;

    private string _verdict = "PROTECTED";
    public string Verdict { get => _verdict; set { _verdict = value; OnPropertyChanged(); } }
    public string AiVerdict { get => Verdict; set => Verdict = value; }
    public string VerdictShort { get; set; } = "PROTECTED";

    private string _badgeColor = "#EF4444";
    public string BadgeColor { get => _badgeColor; set { _badgeColor = value; OnPropertyChanged(); } }
    public string AiBadgeColor { get => BadgeColor; set => BadgeColor = value; }

    private string _badgeBackground = "#2A0E0E";
    public string BadgeBackground { get => _badgeBackground; set { _badgeBackground = value; OnPropertyChanged(); } }

    private string _badgeBorder = "#EF4444";
    public string BadgeBorder { get => _badgeBorder; set { _badgeBorder = value; OnPropertyChanged(); } }

    private string _origin = string.Empty;
    public string Origin { get => _origin; set { _origin = value; OnPropertyChanged(); } }
    public string AiOrigin { get => Origin; set => Origin = value; }

    private string _impact = string.Empty;
    public string Impact { get => _impact; set { _impact = value; OnPropertyChanged(); } }
    public string AiImpact { get => Impact; set => Impact = value; }

    private string _explanation = string.Empty;
    public string Explanation { get => _explanation; set { _explanation = value; OnPropertyChanged(); } }
    public string AiExplanation { get => Explanation; set => Explanation = value; }

    /// <summary>The file's runtime role: what reads it and when.</summary>
    private string _whatItDoes = string.Empty;
    public string WhatItDoes { get => _whatItDoes; set { _whatItDoes = value; OnPropertyChanged(); } }
    public string AiWhatItDoes { get => WhatItDoes; set => WhatItDoes = value; }

    /// <summary>Current state of the file: signed/unsigned, age, regenerable or not.</summary>
    private string _aiCondition = string.Empty;
    public string AiCondition { get => _aiCondition; set { _aiCondition = value; OnPropertyChanged(); } }

    /// <summary>Short factual findings behind the verdict, shown as bullets.</summary>
    private IReadOnlyList<string> _aiEvidence = Array.Empty<string>();
    public IReadOnlyList<string> AiEvidence
    {
        get => _aiEvidence;
        set
        {
            _aiEvidence = value ?? Array.Empty<string>();
            OnPropertyChanged();
        }
    }

    private string _aiConfidenceLabel = string.Empty;
    public string AiConfidenceLabel
    {
        get => _aiConfidenceLabel;
        set { _aiConfidenceLabel = value; OnPropertyChanged(); }
    }

    /// <summary>
    /// True once any report has been applied, including a fallback. The row capsule
    /// binds to this so a fallback is still explained; verification is separate.
    /// </summary>
    private bool _isAiAnalyzed;
    public bool IsAiAnalyzed
    {
        get => _isAiAnalyzed;
        set
        {
            if (_isAiAnalyzed != value)
            {
                _isAiAnalyzed = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsAiOnlineUnverified));
            }
        }
    }

    private bool _isSafe;
    public bool IsSafe { get => _isSafe; set { _isSafe = value; OnPropertyChanged(); } }
    public bool IsAiSafe { get => IsSafe; set => IsSafe = value; }

    // Online AI Intelligence & Deep Forensics
    private bool _isAiAnalyzing;
    public bool IsAiAnalyzing
    {
        get => _isAiAnalyzing;
        set { if (_isAiAnalyzing != value) { _isAiAnalyzing = value; OnPropertyChanged(); } }
    }

    private bool _isAiOnlineVerified;
    public bool IsAiOnlineVerified
    {
        get => _isAiOnlineVerified;
        set
        {
            if (_isAiOnlineVerified != value)
            {
                _isAiOnlineVerified = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsAiOnlineUnverified));
            }
        }
    }

    /// <summary>
    /// True when the row carries a report that is not a verified answer (a local
    /// fallback after a provider failure). The capsule shows it so the user can tell
    /// an authoritative answer from a best-effort one, and retry.
    /// </summary>
    public bool IsAiOnlineUnverified => IsAiAnalyzed && !IsAiOnlineVerified;

    private string _aiRecommendation = string.Empty;
    public string AiRecommendation
    {
        get => _aiRecommendation;
        set { if (_aiRecommendation != value) { _aiRecommendation = value; OnPropertyChanged(); } }
    }

    private string _aiProviderLabel = "Deterministic Rules";
    public string AiProviderLabel
    {
        get => _aiProviderLabel;
        set { if (_aiProviderLabel != value) { _aiProviderLabel = value; OnPropertyChanged(); } }
    }

    private OnlineSafetyReport? _onlineReport;
    public OnlineSafetyReport? OnlineReport
    {
        get => _onlineReport;
        set { if (_onlineReport != value) { _onlineReport = value; OnPropertyChanged(); } }
    }

    public void ApplyOnlineReport(OnlineSafetyReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        OnlineReport = report;
        AiVerdict = report.VerdictDisplay;
        VerdictShort = report.VerdictDisplay;
        SafetyScore = report.SafetyScore;
        BadgeColor = report.BadgeColor;
        BadgeBackground = report.BadgeBackground;
        BadgeBorder = report.BadgeBorder;
        Origin = report.Origin;
        Impact = report.ImpactIfDeleted;
        Explanation = report.WhatIsIt;
        WhatItDoes = report.WhatItDoes;
        AiCondition = report.Condition;
        AiEvidence = report.Evidence;
        AiConfidenceLabel = report.Confidence > 0 ? $"{report.Confidence}% confidence" : string.Empty;
        AiRecommendation = report.Recommendation;
        IsSafe = report.Verdict is OnlineSafetyVerdict.SafeToDelete;

        // A heuristic fallback after a provider error is shown, but it is not verified:
        // the row must stay eligible for a retry and the cache must not keep it.
        IsAiOnlineVerified = report.IsVerified;
        IsAiAnalyzed = true;
        IsAiAnalyzing = false;
        AiProviderLabel = report.ProviderUsed;

        OnPropertyChanged(nameof(AiVerdict));
        OnPropertyChanged(nameof(VerdictShort));
        OnPropertyChanged(nameof(SafetyScore));
        OnPropertyChanged(nameof(BadgeColor));
        OnPropertyChanged(nameof(BadgeBackground));
        OnPropertyChanged(nameof(BadgeBorder));
        OnPropertyChanged(nameof(AiBadgeColor));
        OnPropertyChanged(nameof(Origin));
        OnPropertyChanged(nameof(AiOrigin));
        OnPropertyChanged(nameof(Impact));
        OnPropertyChanged(nameof(AiImpact));
        OnPropertyChanged(nameof(Explanation));
        OnPropertyChanged(nameof(AiExplanation));
        OnPropertyChanged(nameof(WhatItDoes));
        OnPropertyChanged(nameof(AiWhatItDoes));
        OnPropertyChanged(nameof(AiCondition));
        OnPropertyChanged(nameof(AiEvidence));
        OnPropertyChanged(nameof(AiConfidenceLabel));
        OnPropertyChanged(nameof(AiRecommendation));
        OnPropertyChanged(nameof(IsSafe));
        OnPropertyChanged(nameof(IsAiSafe));
        OnPropertyChanged(nameof(IsAiOnlineVerified));
        OnPropertyChanged(nameof(IsAiAnalyzed));
        OnPropertyChanged(nameof(IsAiAnalyzing));
        OnPropertyChanged(nameof(AiProviderLabel));
        OnPropertyChanged(nameof(OnlineReport));
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        var handler = PropertyChanged;
        if (handler == null) return;

        // BatchAnalyzeWithAiAsync fans out four-wide with ConfigureAwait(false), so once the
        // semaphore is saturated the remaining items - and every continuation after their
        // awaits - resume on a thread-pool thread with no SynchronizationContext. Raising
        // PropertyChanged from there made WPF throw on the cross-thread collection/binding
        // change, which surfaced as the analysis silently failing past the first four files.
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => handler(this, new PropertyChangedEventArgs(propertyName)));
            return;
        }

        // No WPF Application (headless CLI): the same cross-thread raise now fails
        // with RPC_E_WRONG_THREAD instead, so hand it to the host's UI marshaler.
        if (dispatcher == null)
        {
            UiDispatcher.Invoke(() => handler(this, new PropertyChangedEventArgs(propertyName)));
            return;
        }

        handler(this, new PropertyChangedEventArgs(propertyName));
    }
}

public class LargeFileScanResult
{
    public List<LargeFileInfo> Files { get; set; } = new();
    public int TotalDiscovered { get; set; }
    public int DisplayLimit { get; set; }
    public bool WasTruncated => TotalDiscovered > DisplayLimit;
    public long TotalBytesScanned { get; set; }
    public int DirectoriesScanned { get; set; }
    public List<string> InaccessibleDirectories { get; set; } = new();
    public bool ScanCompleted { get; set; } = true;

    /// <summary>
    /// True when the scan stopped descending at the depth cap with directories
    /// unvisited. Previously the cap silently truncated while ScanCompleted stayed
    /// true, presenting a partial hunt as complete.
    /// </summary>
    public bool TruncatedByDepth { get; set; }

    /// <summary>Directories not descended into because of the depth cap.</summary>
    public int DirectoriesSkippedByDepth { get; set; }
}

public static class LargeFileHunterService
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        [MarshalAs(UnmanagedType.U4)]
        public int wFunc;
        public string pFrom;
        public string pTo;
        public short fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string lpszProgressTitle;
    }

    private const int FO_DELETE = 0x0003;
    private const short FOF_NORECURSEREPARSE = unchecked((short)0x8000);
    private const short FOF_ALLOWUNDO = 0x0040;
    private const short FOF_NOCONFIRMATION = 0x0010;
    private const short FOF_SILENT = 0x0004;

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);

    private static readonly FrozenSet<string> ExcludedDirectoryNames = new string[]
    {
        "$Recycle.Bin",
        "$RECYCLE.BIN",
        "System Volume Information",
        "Windows",
        "Recovery",
        "Boot",
        "WinSxS",
        "node_modules",
        ".git"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> ExcludedFileNames = new string[]
    {
        "pagefile.sys",
        "hiberfil.sys",
        "swapfile.sys",
        "dumpstack.log",
        "bootmgr"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static async Task<LargeFileScanResult> ScanLargeFilesAsync(
        long minSizeBytes = 50L * 1024 * 1024,
        string targetScope = "ALL",
        int maxResults = 250,
        IProgress<int>? progress = null,
        CancellationToken ct = default,
        bool excludeSystem = false)
    {
        return await Task.Run(() =>
        {
            var allResults = new List<LargeFileInfo>();
            var inaccessibleDirs = new List<string>();
            var rootsToScan = ResolveRoots(targetScope, excludeSystem);

            int totalRoots = rootsToScan.Count;
            int currentRootIndex = 0;
            int dirsScanned = 0;
            long totalBytesScanned = 0;
            bool scanCompleted = true;
            int dirsSkippedByDepth = 0;

            foreach (var root in rootsToScan)
            {
                if (ct.IsCancellationRequested) { scanCompleted = false; break; }
                currentRootIndex++;

                if (!Directory.Exists(root)) continue;

                var dirStack = new Stack<(string Path, int Depth)>();
                dirStack.Push((root, 0));

                const int maxDepth = 12;

                while (dirStack.Count > 0)
                {
                    if (ct.IsCancellationRequested) { scanCompleted = false; break; }

                    var (currentDir, depth) = dirStack.Pop();
                    DirectoryInfo dirInfo;

                    try
                    {
                        dirInfo = new DirectoryInfo(currentDir);
                        if ((dirInfo.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if (ExcludedDirectoryNames.Contains(dirInfo.Name)) continue;
                    }
                    catch
                    {
                        continue;
                    }

                    dirsScanned++;

                    // ONE enumeration pass per directory (the previous two-pass walk -
                    // EnumerateDirectories then EnumerateFiles - opened every folder
                    // twice). Reparse entries are skipped by the enumeration itself.
                    try
                    {
                        var children = dirInfo.EnumerateFileSystemInfos("*", new EnumerationOptions
                        {
                            IgnoreInaccessible = true,
                            RecurseSubdirectories = false,
                            AttributesToSkip = FileAttributes.ReparsePoint
                        });

                        foreach (var child in children)
                        {
                            if (child is DirectoryInfo subDir)
                            {
                                if (ExcludedDirectoryNames.Contains(subDir.Name)) continue;
                                if (depth < maxDepth)
                                {
                                    dirStack.Push((subDir.FullName, depth + 1));
                                }
                                else
                                {
                                    dirsSkippedByDepth++;
                                }

                                continue;
                            }

                            if (child is not FileInfo file) continue;
                            if (ct.IsCancellationRequested) { scanCompleted = false; break; }
                            if (ExcludedFileNames.Contains(file.Name)) continue;

                            try
                            {
                                long length = file.Length;
                                totalBytesScanned += length;
                                if (length >= minSizeBytes)
                                {
                                    var (cat, icon) = ClassifyFileCategory(file.Extension);
                                    var safety = FileSafetyEngine.Analyze(file.FullName, fileName: file.Name, category: cat, sizeBytes: length, lastModified: file.LastWriteTime);

                                    allResults.Add(new LargeFileInfo
                                    {
                                        FilePath = file.FullName,
                                        FileName = file.Name,
                                        SizeBytes = length,
                                        LastModified = file.LastWriteTime,
                                        Category = cat,
                                        CategoryIcon = icon,
                                        SafetyScore = safety.SafetyScore,
                                        SafetyTier = safety.Tier,
                                        Verdict = safety.Verdict,
                                        VerdictShort = safety.VerdictShort,
                                        BadgeColor = safety.BadgeColor,
                                        BadgeBackground = safety.BadgeBackground,
                                        BadgeBorder = safety.BadgeBorder,
                                        Origin = safety.Origin,
                                        Impact = safety.Impact,
                                        Explanation = safety.Explanation,
                                        IsSafe = safety.IsSafeToClean,
                                        IsSelected = false
                                    });
                                }
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Trace.WriteLine($"[Deltempo] File query suppressed: {ex.Message}");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        inaccessibleDirs.Add(currentDir);
                        System.Diagnostics.Trace.WriteLine($"[Deltempo] File enumeration suppressed: {ex.Message}");
                    }
                }

                progress?.Report((int)((double)currentRootIndex / totalRoots * 100));
            }

            var sorted = allResults.OrderByDescending(f => f.SizeBytes).ToList();
            int totalCount = sorted.Count;
            var displayFiles = sorted.Take(maxResults).ToList();

            return new LargeFileScanResult
            {
                Files = displayFiles,
                TotalDiscovered = totalCount,
                DisplayLimit = maxResults,
                TotalBytesScanned = totalBytesScanned,
                DirectoriesScanned = dirsScanned,
                InaccessibleDirectories = inaccessibleDirs,
                ScanCompleted = scanCompleted,
                TruncatedByDepth = dirsSkippedByDepth > 0,
                DirectoriesSkippedByDepth = dirsSkippedByDepth
            };
        }, ct);
    }

    public static List<string> GetAvailableDrives()
    {
        try
        {
            return DriveInfo.GetDrives()
                .Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                .Select(d => d.Name.TrimEnd('\\'))
                .ToList();
        }
        catch
        {
            return new List<string> { "C:" };
        }
    }

    private static List<string> ResolveRoots(string targetScope, bool excludeSystem = false)
    {
        var roots = new List<string>();
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (string.Equals(targetScope, "USER", StringComparison.OrdinalIgnoreCase))
        {
            if (Directory.Exists(userProfile)) roots.Add(userProfile);

            string oneDrive = Path.Combine(userProfile, "OneDrive");
            if (Directory.Exists(oneDrive) && !roots.Contains(oneDrive)) roots.Add(oneDrive);

            return roots;
        }

        if (!string.Equals(targetScope, "ALL", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(targetScope))
        {
            if (Directory.Exists(targetScope))
            {
                roots.Add(Path.GetFullPath(targetScope));
                return roots;
            }

            string localPath = Path.GetFullPath(targetScope);
            if (Directory.Exists(localPath))
            {
                roots.Add(localPath);
                return roots;
            }

            string userFolder = Path.Combine(userProfile, targetScope);
            if (Directory.Exists(userFolder))
            {
                roots.Add(userFolder);
                return roots;
            }

            string cleanDrive = targetScope.Trim().TrimEnd('\\');
            if (cleanDrive.Length == 1) cleanDrive += ":";
            cleanDrive += "\\";

            if (Directory.Exists(cleanDrive))
            {
                roots.Add(cleanDrive);
                return roots;
            }
        }

        try
        {
            var fixedDrives = DriveInfo.GetDrives()
                .Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                .ToList();

            foreach (var drive in fixedDrives)
            {
                if (excludeSystem)
                {
                    string root = drive.RootDirectory.FullName.TrimEnd('\\').ToUpperInvariant();
                    if (root == "C:\\" || root == "D:\\") continue;
                }
                roots.Add(drive.RootDirectory.FullName);
            }
        }
        catch
        {
            if (!excludeSystem) roots.Add(@"C:\");
        }

        return roots;
    }

    public static (string Category, string Icon) ClassifyFileCategory(string ext)
    {
        ArgumentNullException.ThrowIfNull(ext);

        var lower = ext.ToLowerInvariant();
        return lower switch
        {
            ".iso" or ".msi" or ".pkg" or ".dmg" or ".setup" => ("Installer / ISO", "\uE8B7"),
            ".exe" or ".dll" or ".sys" => ("Application / Binary", "\uE756"),
            ".mp4" or ".mkv" or ".avi" or ".mov" or ".wmv" or ".flv" or ".webm" or ".m4v" => ("Video / Media", "\uE714"),
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".bz2" or ".xz" or ".tgz" => ("Archive", "\uF012"),
            ".pak" or ".bundle" or ".assets" or ".obb" or ".wad" => ("Game Asset / Pak", "\uE7FC"),
            ".gguf" or ".safetensors" or ".onnx" or ".pt" or ".pth" or ".ckpt" or ".model" => ("AI Model / Weights", "\uE943"),
            // '.bin' is a generic binary container (disc image, firmware, game data,
            // model weights). Claiming a category was a guess, and it contradicted the
            // report engine, so it is surfaced honestly.
            ".bin" => ("Binary / Data", "\uE8A5"),
            ".vmdk" or ".vhd" or ".vhdx" or ".qcow2" or ".img" or ".vdi" => ("Virtual Disk / Image", "\uEDA2"),
            ".dmp" or ".log" or ".bak" or ".old" or ".tmp" or ".part" or ".crdownload" => ("Dump / Temp / Download", "\uE9F9"),
            ".pdf" or ".psd" or ".ai" or ".blend" or ".prproj" or ".aep" or ".dwg" => ("Creative / Project", "\uE790"),
            _ => ("Document / Other", "\uE8A5")
        };
    }

    public static bool MoveToRecycleBin(string filePath)
    {
        try
        {
            if (!File.Exists(filePath) && !Directory.Exists(filePath)) return false;

            // Never recycle a reparse point. SHFileOperation without FOF_NORECURSEREPARSE recurses
            // into a junction and deletes the TARGET's contents, not the link. The link itself
            // is filesystem structure rather than a cleaning target, so refuse either way.
            if (WinTempCleaner.Core.Safety.PathSecurity.IsReparsePointOrLink(filePath))
            {
                Trace.WriteLine($"[Deltempo] MoveToRecycleBin refused reparse point: {filePath}");
                return false;
            }

            // Strict TOCTOU pre-deletion revalidation. Previously this ran only for files, so a
            // directory reached SHFileOperation with no revalidation at all. No size expectation
            // is passed: the previous `expectedSize: -1` sentinel bound to the non-nullable
            // overload and made the drift check fail EVERY file (real size is never -1).
            if (!WinTempCleaner.Core.Cleaning.CleanupExecutor.RevalidateBeforeDeletion(filePath, string.Empty, out string failureReason))
            {
                Trace.WriteLine($"[Deltempo] MoveToRecycleBin blocked by safety revalidation: {failureReason} for {filePath}");
                return false;
            }

            var shf = new SHFILEOPSTRUCT
            {
                wFunc = FO_DELETE,
                pFrom = filePath + '\0' + '\0',
                fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NORECURSEREPARSE
            };

            int res = SHFileOperation(ref shf);

            // SHFileOperation can return 0 for a part-aborted operation; only claim success
            // when nothing aborted and the path is verifiably gone.
            return res == 0
                && !shf.fAnyOperationsAborted
                && !File.Exists(filePath)
                && !Directory.Exists(filePath);
        }
        catch
        {
            return false;
        }
    }

    // Recycled, not freed: the bytes stay on the volume until the user empties
    // the Recycle Bin, so callers must not report this total as reclaimed space.
    public static (int Succeeded, int Failed, long TotalRecycledBytes) BatchMoveToRecycleBin(IEnumerable<LargeFileInfo> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        int succ = 0;
        int fail = 0;
        long recycled = 0;

        foreach (var item in files)
        {
            if (MoveToRecycleBin(item.FilePath))
            {
                succ++;
                recycled += item.SizeBytes;
            }
            else
            {
                fail++;
            }
        }

        return (succ, fail, recycled);
    }

    public static void OpenWindowsRecycleBin()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "shell:RecycleBinFolder",
                UseShellExecute = true
            });
        }
        catch { }
    }

    /// <summary>Whether an Ask-AI request can run, and why not when it cannot.</summary>
    public enum AiReadiness
    {
        /// <summary>The configured provider can be called.</summary>
        Ready,
        /// <summary>BuiltIn: the local knowledge base answers, which is a valid outcome.</summary>
        BuiltInLocal,
        /// <summary>A cloud provider is selected but the master switch is off.</summary>
        SwitchOff,
        /// <summary>A cloud provider is selected but no key is saved for it.</summary>
        MissingKey,
    }

    /// <summary>
    /// Classifies why an Ask-AI request cannot run, so a surface can act on the reason
    /// instead of only printing it.
    /// </summary>
    /// <remarks>
    /// Without this, pressing Ask AI while the master switch was off produced a fully
    /// rendered "Local Intelligence (Offline)" verdict with no explanation, so a user who
    /// had just chosen OpenRouter in Settings concluded their provider was being ignored.
    /// The switch, not the provider, was off.
    /// </remarks>
    public static AiReadiness GetAiReadiness(out string? reason)
    {
        AppSettings settings = SettingsService.Current;

        if (string.IsNullOrWhiteSpace(settings.AiProvider) ||
            settings.AiProvider.Equals("BuiltIn", StringComparison.OrdinalIgnoreCase))
        {
            // BuiltIn is a valid choice, just not an online one: it answers from the local
            // knowledge base, so there is nothing to block and nothing to warn about.
            reason = null;
            return AiReadiness.BuiltInLocal;
        }

        if (!settings.EnableOnlineAiSafety)
        {
            reason = "Online file intelligence is off, so nothing was sent to a provider. " +
                     "Turn on 'AI & Online File Intelligence' in Settings to use " +
                     $"{settings.AiProvider} for large-file analysis.";
            return AiReadiness.SwitchOff;
        }

        if (AiModelCatalog.TryGetProvider(settings.AiProvider, out var descriptor) &&
            descriptor.RequiresApiKey &&
            string.IsNullOrWhiteSpace(settings.GetAiApiKey()))
        {
            reason = $"No API key is saved for {settings.AiProvider}. Add one in Settings and press Test to verify it.";
            return AiReadiness.MissingKey;
        }

        reason = null;
        return AiReadiness.Ready;
    }

    // NOTE: GetAiUnavailableReason used to wrap GetAiReadiness here, mapping
    // Ready/BuiltInLocal to null. No product code called it - the WPF shell reads
    // GetAiReadiness(out reason) directly - so the suite was pinning a dead
    // convenience method. The test now pins the API the product actually uses.

    /// <summary>
    /// Turns the master switch on when, and only when, the user has explicitly asked for an
    /// AI answer and a cloud provider is already configured with a key.
    /// </summary>
    /// <remarks>
    /// Pressing "Ask AI" is the consent; the switch is a second gate in front of an intent
    /// the user just expressed twice (they chose the provider, they saved the key, they
    /// pressed the button). Requiring them to go back to Settings first is what made a
    /// correctly configured provider look ignored. This is called ONLY from that gesture -
    /// never at startup, never on a background scan - so nothing leaves the machine without
    /// the click that asked for it.
    /// </remarks>
    public static bool TryEnableConfiguredProvider()
    {
        AppSettings settings = SettingsService.Current;

        if (settings.EnableOnlineAiSafety)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(settings.AiProvider) ||
            settings.AiProvider.Equals("BuiltIn", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (AiModelCatalog.TryGetProvider(settings.AiProvider, out var descriptor) &&
            descriptor.RequiresApiKey &&
            string.IsNullOrWhiteSpace(settings.GetAiApiKey()))
        {
            return false;
        }

        SettingsService.Update(s => s.EnableOnlineAiSafety = true);
        return true;
    }

    /// <summary>
    /// How one file's online analysis ended. The distinction the batch needs is
    /// "this file failed" versus "the provider refused us" - only the second one
    /// makes every remaining file hopeless.
    /// </summary>
    public enum AiItemOutcome
    {
        /// <summary>The provider answered, or the local fallback answered.</summary>
        Completed,
        /// <summary>The analysis failed for a reason specific to this file.</summary>
        Failed,
        /// <summary>
        /// The provider refused at ACCOUNT level - rate limit, no credit, unreachable
        /// provider, rejected key, retired model. Every remaining file will fail the
        /// same way, so a batch must stop rather than pay the provider's timeout once
        /// per file.
        /// </summary>
        ProviderRefused
    }

    public static async Task<AiItemOutcome> AnalyzeItemWithAiAsync(LargeFileInfo item, CancellationToken ct = default)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return AiItemOutcome.Completed;

        item.IsAiAnalyzing = true;
        try
        {
            var report = await OnlineFileIntelligenceService.AnalyzeFileAsync(item.FilePath, ct);
            item.ApplyOnlineReport(report);
            return report.ProviderRefused ? AiItemOutcome.ProviderRefused : AiItemOutcome.Completed;
        }
        catch (OperationCanceledException)
        {
            // Cancellation is not a failed analysis and must not be cached, but the row
            // still has to stop saying "Analyzing..." forever.
            item.IsAiAnalyzing = false;
            item.AiProviderLabel = "Analysis cancelled";
            return AiItemOutcome.Failed;
        }
        catch (Exception ex)
        {
            // Provider failures are converted to fallback reports upstream, so reaching
            // here means something unexpected (I/O, permissions). Show it on the row
            // instead of failing silently behind a spinner.
            System.Diagnostics.Trace.WriteLine($"[Deltempo AI] Item analysis error: {ex.Message}");
            item.IsAiAnalyzing = false;
            item.IsAiAnalyzed = true;
            item.AiProviderLabel = "Analysis failed";
            item.AiRecommendation = $"AI analysis could not complete: {ex.Message}";
            return AiItemOutcome.Failed;
        }
    }

    /// <summary>
    /// The Ask-AI target rule WPF's AskAiSelectedLargeFiles_Click encoded inline
    /// (MainWindow.Settings.cs): analyze the ticked files; with no tick fall back
    /// to everything that was never verified online; with everything verified,
    /// re-analyze all of them. Shared by the WPF handler and
    /// the post-scan auto-query so one rule cannot drift into three.
    /// </summary>
    public static List<LargeFileInfo> SelectAnalyzeTargets(IEnumerable<LargeFileInfo> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        List<LargeFileInfo> all = files.ToList();

        List<LargeFileInfo> targets = all.Where(f => f.IsSelected).ToList();
        if (targets.Count == 0)
        {
            targets = all.Where(f => !f.IsAiOnlineVerified).ToList();
        }
        if (targets.Count == 0)
        {
            targets = all;
        }

        return targets;
    }

    /// <summary>
    /// Human-readable provider/model actually used by the next AI batch. The manual
    /// "Analyze with AI" action shows this so a user can see that the settings they chose
    /// are the ones being applied, instead of guessing from a generic spinner.
    /// </summary>
    public static string GetConfiguredAiLabel()
    {
        var settings = SettingsService.Current;
        if (string.IsNullOrWhiteSpace(settings.AiProvider) ||
            settings.AiProvider.Equals("BuiltIn", StringComparison.OrdinalIgnoreCase))
        {
            return "Built-in Knowledge Engine";
        }

        // An empty saved model is normal: changing provider clears it and the catalog
        // supplies the provider default. DescribeChosenModel rejects an empty id, so
        // resolving first is what keeps the batch label from throwing before a single
        // file is analysed.
        string model = AiModelCatalog.ResolveModelId(settings.AiProvider, settings.AiModelName);
        return AiModelCatalog.DescribeChosenModel(settings.AiProvider, model);
    }

    public static async Task BatchAnalyzeWithAiAsync(
        IEnumerable<LargeFileInfo> items,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var list = items.ToList();
        int total = list.Count;
        if (total == 0) return;

        using var throttler = new SemaphoreSlim(4);
        int processed = 0;
        int providerRefused = 0;

        // Stops the REST of the batch when the provider refuses at account level.
        // It is deliberately separate from the caller's token: the files already in
        // flight must finish, and the user's own cancel must still reach everything.
        using var refusalGate = new CancellationTokenSource();

        var tasks = list.Select(async item =>
        {
            await throttler.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (ct.IsCancellationRequested) return;
                if (refusalGate.IsCancellationRequested) return;   // provider said no

                AiItemOutcome outcome = await AnalyzeItemWithAiAsync(item, ct).ConfigureAwait(false);
                if (outcome == AiItemOutcome.ProviderRefused)
                {
                    Interlocked.Increment(ref providerRefused);
                    try { refusalGate.Cancel(); } catch { }
                }
            }
            finally
            {
                int current = Interlocked.Increment(ref processed);
                progress?.Report((int)((double)current / total * 100));
                throttler.Release();
            }
        });

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Cancelling the scan is a normal user action, and each row already reports
            // its own "Analysis cancelled" state. Letting the cancellation escape here
            // reached async void click handlers, where it is an unhandled exception and
            // takes the app down.
        }

        if (providerRefused > 0)
        {
            // Say WHY the batch stopped, in the app's own log. Previously each file
            // failed silently in turn: a 500-file batch against a rate-limited provider
            // produced 500 timeouts - minutes of waiting - and the rows simply showed
            // the local fallback answer.
            System.Diagnostics.Trace.WriteLine(
                $"[Deltempo AI] Batch stopped after {processed} of {total} files: the provider refused " +
                "at account level (rate limit, no credit, unreachable provider or rejected key). " +
                "Every remaining file would fail the same way, so the rest was skipped.");
        }
    }
}
