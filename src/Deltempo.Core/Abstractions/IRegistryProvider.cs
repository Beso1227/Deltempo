using Microsoft.Win32;

namespace WinTempCleaner.Core.Abstractions;

/// <summary>
/// Registry access targeting HKEY_CURRENT_USER. (The IRegistryProvider interface
/// that once sat here was removed: nothing consumed it as a type.)
/// </summary>
public class WindowsRegistryProvider
{
    public static readonly WindowsRegistryProvider Instance = new();

    public object? GetCurrentUserValue(string subKey, string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(subKey);
        return key?.GetValue(valueName);
    }

    public void SetCurrentUserValue(string subKey, string valueName, object value, RegistryValueKind valueKind = RegistryValueKind.String)
    {
        using var key = Registry.CurrentUser.CreateSubKey(subKey);
        key.SetValue(valueName, value, valueKind);
    }

    public void DeleteCurrentUserValue(string subKey, string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(subKey, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }
}
