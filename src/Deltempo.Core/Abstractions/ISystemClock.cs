using System;

namespace WinTempCleaner.Core.Abstractions;

/// <summary>
/// System UTC clock. (The ISystemClock interface that once sat here was removed:
/// nothing in production consumed it as a type.)
/// </summary>
public class SystemClock
{
    public static readonly SystemClock Instance = new();
    public DateTime UtcNow => DateTime.UtcNow;
}
