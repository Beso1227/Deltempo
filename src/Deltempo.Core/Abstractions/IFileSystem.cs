using System.Collections.Generic;
using System.IO;

namespace WinTempCleaner.Core.Abstractions;

/// <summary>
/// Direct physical file system access. (The IFileSystem interface that once sat here
/// was removed: production code never consumed it as a type, so the seam only made
/// tests look dependency-injected while bypassing the very wiring under test.)
/// </summary>
public class PhysicalFileSystem
{
    public static readonly PhysicalFileSystem Instance = new();

    public bool FileExists(string path) => File.Exists(path);
    public bool DirectoryExists(string path) => Directory.Exists(path);
    public long GetFileSize(string path) => new FileInfo(path).Length;
    public DateTime GetLastWriteTimeUtc(string path) => File.GetLastWriteTimeUtc(path);
    public void DeleteFile(string path) => File.Delete(path);
    public void DeleteDirectory(string path, bool recursive) => Directory.Delete(path, recursive);
    public IEnumerable<string> EnumerateFiles(string path, string searchPattern = "*", SearchOption searchOption = SearchOption.TopDirectoryOnly) =>
        Directory.EnumerateFiles(path, searchPattern, searchOption);
    public IEnumerable<string> EnumerateDirectories(string path, string searchPattern = "*", SearchOption searchOption = SearchOption.TopDirectoryOnly) =>
        Directory.EnumerateDirectories(path, searchPattern, searchOption);
}
