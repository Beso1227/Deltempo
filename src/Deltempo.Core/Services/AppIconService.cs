using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace WinTempCleaner.Models;

/// <summary>
/// Extracts an application's icon and returns it as PNG-encoded bytes.
///
/// The returned bytes are framework-neutral on purpose. This used to hand back
/// a WPF <c>ImageSource</c>, which made every consumer of the icon a WPF
/// consumer - and a headless host cannot render an ImageSource at all. Bytes let the
/// WPF app build a BitmapImage
/// from one shared extraction path, so the two cannot drift apart.
/// </summary>
public static class AppIconService
{
    private static readonly ConcurrentDictionary<string, byte[]?> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly ConcurrentDictionary<string, bool> RemoteDriveCache = new(StringComparer.OrdinalIgnoreCase);

    // The cache is process-lifetime and keyed by registry-supplied strings,
    // so it needs a hard bound: without one, distinct minted keys (each with
    // up to MaxDirectImageBytes of icon data) accumulate until OOM.
    private const int MaxCacheEntries = 2048;
    private const long MaxCacheBytes = 256L * 1024 * 1024;
    private static long _cacheBytes;

    private const int MaxDirectImageBytes = 4 * 1024 * 1024;
    private const uint DriveRemote = 4;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "ExtractIconExW")]
    private static extern uint ExtractIconEx(string szFileName, int nIconIndex, IntPtr[]? phiconLarge, IntPtr[]? phiconSmall, uint nIcons);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetDriveType(string lpRootPathName);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static byte[]? GetAppIcon(string displayIcon, string installLocation, string displayName)
    {
        string rawKey = $"{displayIcon}|{installLocation}|{displayName}";
        if (Cache.TryGetValue(rawKey, out var cached))
        {
            return cached;
        }

        byte[]? icon = ExtractIconInternal(displayIcon, installLocation, displayName);
        Cache[rawKey] = icon;

        long iconBytes = icon?.Length ?? 0;
        long totalBytes = Interlocked.Add(ref _cacheBytes, iconBytes);
        if (Cache.Count > MaxCacheEntries || totalBytes > MaxCacheBytes)
        {
            Cache.Clear();
            Interlocked.Exchange(ref _cacheBytes, iconBytes);
            Cache[rawKey] = icon;
        }

        return icon;
    }

    /// <summary>
    /// True for UNC, device, and network-drive paths. DisplayIcon and
    /// InstallLocation come from registry values an unprivileged same-user
    /// process can write (HKCU); following them in this elevated process
    /// would attempt SMB authentication to an attacker server and hand
    /// attacker content to the icon parsers. Local paths only.
    /// </summary>
    private static bool IsRemoteOrDevicePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;

        string trimmed = path.Trim();
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal)) return true;

        string? root = Path.GetPathRoot(trimmed);
        if (string.IsNullOrEmpty(root)) return false;
        if (root.StartsWith(@"\\", StringComparison.Ordinal)) return true;

        try
        {
            // Drive type cannot change under a mounted volume during a session;
            // cache it instead of two syscalls per registry value per app.
            return RemoteDriveCache.GetOrAdd(root, r => GetDriveType(r) == DriveRemote);
        }
        catch
        {
            return false;
        }
    }

    private static byte[]? ExtractIconInternal(string displayIcon, string installLocation, string displayName)
    {
        try
        {
            // 1. Try DisplayIcon from registry
            if (!string.IsNullOrWhiteSpace(displayIcon))
            {
                var (filePath, index) = ParseIconPath(displayIcon);
                if (!string.IsNullOrWhiteSpace(filePath) && !IsRemoteOrDevicePath(filePath) && File.Exists(filePath))
                {
                    var img = ExtractFromFile(filePath, index);
                    if (img != null) return img;
                }
            }

            // 2. Try InstallLocation for executables or standalone icons
            if (!string.IsNullOrWhiteSpace(installLocation))
            {
                string expLocation = Environment.ExpandEnvironmentVariables(installLocation.Trim('\"', '\''));
                if (!IsRemoteOrDevicePath(expLocation) && Directory.Exists(expLocation))
                {
                    // Check for standalone .ico or .png files in the root folder
                    try
                    {
                        var iconFiles = Directory.GetFiles(expLocation, "*.ico", SearchOption.TopDirectoryOnly);
                        if (iconFiles.Length > 0)
                        {
                            var img = LoadDirectImage(iconFiles[0]);
                            if (img != null) return img;
                        }
                    }
                    catch { }

                    // Check for main executable
                    try
                    {
                        var exeFiles = Directory.GetFiles(expLocation, "*.exe", SearchOption.TopDirectoryOnly);
                        foreach (var exe in exeFiles)
                        {
                            string fileName = Path.GetFileName(exe);
                            if (fileName.StartsWith("unins", StringComparison.OrdinalIgnoreCase) ||
                                fileName.StartsWith("setup", StringComparison.OrdinalIgnoreCase) ||
                                fileName.StartsWith("helper", StringComparison.OrdinalIgnoreCase) ||
                                fileName.StartsWith("crash", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            var img = ExtractFromFile(exe, 0);
                            if (img != null) return img;
                        }
                    }
                    catch { }
                }
            }
        }
        catch
        {
            // Fallback gracefully on any system GDI/IO anomaly
        }

        return null;
    }

    private static (string FilePath, int Index) ParseIconPath(string raw)
    {
        string clean = Environment.ExpandEnvironmentVariables(raw.Trim('\"', '\'').Trim());
        int commaIndex = clean.LastIndexOf(',');
        if (commaIndex > 0)
        {
            string pathPart = clean[..commaIndex].Trim('\"', '\'').Trim();
            string indexPart = clean[(commaIndex + 1)..].Trim();
            if (int.TryParse(indexPart, out int idx))
            {
                return (pathPart, idx);
            }
            return (pathPart, 0);
        }
        return (clean, 0);
    }

    private static byte[]? ExtractFromFile(string filePath, int index)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return null;
        if (IsRemoteOrDevicePath(filePath)) return null;

        if (filePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            // Already the format we hand back - no decode/re-encode round trip.
            var direct = LoadDirectImage(filePath);
            if (direct != null) return direct;
        }
        else if (filePath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
        {
            // An .ico is a container, not a PNG. The old WPF path could hand the
            // container straight to BitmapImage; bytes have to be re-encoded.
            var converted = ConvertIcoFileToPng(filePath);
            if (converted != null) return converted;
        }

        IntPtr[] largeIcons = new IntPtr[1];
        IntPtr[] smallIcons = new IntPtr[1];

        try
        {
            uint extracted = ExtractIconEx(filePath, index, largeIcons, smallIcons, 1);
            IntPtr hIcon = (smallIcons[0] != IntPtr.Zero) ? smallIcons[0] : largeIcons[0];

            if (hIcon != IntPtr.Zero)
            {
                return EncodeHIcon(hIcon);
            }
        }
        catch
        {
            // Ignore
        }
        finally
        {
            if (largeIcons[0] != IntPtr.Zero) DestroyIcon(largeIcons[0]);
            if (smallIcons[0] != IntPtr.Zero && smallIcons[0] != largeIcons[0]) DestroyIcon(smallIcons[0]);
        }

        return null;
    }

    /// <summary>
    /// Encodes a live HICON to PNG bytes.
    ///
    /// <see cref="Icon.FromHandle(IntPtr)"/> does not take ownership of the
    /// handle, so the caller still destroys it. Going through FromHandle (rather
    /// than constructing an Icon at a chosen size) keeps GDI+ at the icon's own
    /// resolution instead of resampling a 16x16 shell icon up to 32x32.
    /// </summary>
    private static byte[]? EncodeHIcon(IntPtr hIcon)
    {
        try
        {
            using var icon = Icon.FromHandle(hIcon);
            using var bitmap = icon.ToBitmap();
            using var buffer = new MemoryStream();

            bitmap.Save(buffer, System.Drawing.Imaging.ImageFormat.Png);
            return buffer.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static byte[]? ConvertIcoFileToPng(string filePath)
    {
        try
        {
            using var icon = new Icon(filePath);
            using var bitmap = icon.ToBitmap();
            using var buffer = new MemoryStream();

            bitmap.Save(buffer, System.Drawing.Imaging.ImageFormat.Png);
            return buffer.ToArray();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Returns a PNG file's bytes verbatim, capped: the path is
    /// registry-supplied, so an unbounded read would let a planted huge
    /// "icon" exhaust the elevated process (and then sit in the cache).
    /// </summary>
    private static byte[]? LoadDirectImage(string filePath)
    {
        try
        {
            if (IsRemoteOrDevicePath(filePath)) return null;

            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length == 0 || info.Length > MaxDirectImageBytes) return null;
            return File.ReadAllBytes(filePath);
        }
        catch
        {
            return null;
        }
    }
}
