using Microsoft.Win32;

namespace MyTube;

/// <summary>
/// Windows 시작 시 자동 실행 등록/해제.
/// HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run 의 "MyTube" 값을 사용한다.
/// </summary>
internal static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MyTube";

    /// <summary>현재 자동 실행에 등록되어 있는지 여부.</summary>
    public static bool IsEnabled()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>자동 실행 등록(true) 또는 해제(false). 실패해도 예외를 던지지 않는다.</summary>
    /// <returns>요청대로 적용되었으면 true.</returns>
    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (enabled)
            {
                key.SetValue(ValueName, "\"" + ExePath() + "\"", RegistryValueKind.String);
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string ExePath()
    {
        string? p = Environment.ProcessPath;
        return string.IsNullOrEmpty(p) ? Application.ExecutablePath : p;
    }
}
