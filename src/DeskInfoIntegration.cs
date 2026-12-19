using System.Diagnostics;
using System.IO;

namespace MyTube;

/// <summary>
/// "시작 메뉴"에 DeskInfo가 등록돼 있는 경우에만, MyTube 프로세스의 시작/종료를
/// DeskInfo에 알린다.
///   시작 시: DeskInfo.exe --add-program MyTube [process-id]
///   종료 시: DeskInfo.exe --del-program [process-id]
/// </summary>
internal static class DeskInfoIntegration
{
    private const string ProgramName = "MyTube";

    private static string? _deskInfoExe; // 시작 메뉴에서 찾은 DeskInfo 실행 경로
    private static bool _active;

    /// <summary>프로세스 시작 시 호출. DeskInfo가 시작 메뉴에 있으면 add-program 실행.</summary>
    public static void OnStartup()
    {
        _deskInfoExe = FindDeskInfoInStartMenu();
        if (_deskInfoExe is null)
        {
            return;
        }

        _active = true;
        Run($"--add-program {ProgramName} {Environment.ProcessId}");
    }

    /// <summary>프로세스 종료 시 호출. 시작 때 등록했다면 del-program 실행.</summary>
    public static void OnExit()
    {
        if (!_active)
        {
            return;
        }

        Run($"--del-program {Environment.ProcessId}");
    }

    /// <summary>
    /// 사용자/공용 시작 메뉴의 Programs 폴더에서 DeskInfo 바로가기(.lnk)를 찾는다.
    /// 찾으면 바로가기가 가리키는 실행 파일 경로를, 없으면 null 을 반환한다
    /// (경로를 특정 못 하면 PATH 상의 "DeskInfo.exe" 로 대체).
    /// </summary>
    private static string? FindDeskInfoInStartMenu()
    {
        string[] roots =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),        // 사용자 시작 메뉴
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),  // 모든 사용자 시작 메뉴
        };

        string? fallback = null;
        foreach (string root in roots)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                continue;
            }

            IEnumerable<string> shortcuts;
            try
            {
                shortcuts = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories);
            }
            catch
            {
                continue;
            }

            foreach (string lnk in shortcuts)
            {
                string name = Path.GetFileNameWithoutExtension(lnk);
                if (!name.Contains("DeskInfo", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string? target = ResolveShortcutTarget(lnk);
                if (target is not null
                    && target.Contains("DeskInfo.exe", StringComparison.OrdinalIgnoreCase)
                    && File.Exists(target))
                {
                    return target;
                }

                // 이름은 DeskInfo지만 대상을 확인 못 한 경우 PATH 상의 실행 파일로 대체.
                fallback ??= "DeskInfo.exe";
            }
        }

        return fallback;
    }

    /// <summary>WScript.Shell COM으로 .lnk 바로가기가 가리키는 대상 경로를 얻는다.</summary>
    private static string? ResolveShortcutTarget(string lnkPath)
    {
        try
        {
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                return null;
            }

            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell is null)
            {
                return null;
            }

            try
            {
                dynamic shortcut = shell.CreateShortcut(lnkPath);
                string? target = shortcut.TargetPath as string;
                return string.IsNullOrWhiteSpace(target) ? null : target;
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
            }
        }
        catch
        {
            return null;
        }
    }

    private static void Run(string arguments)
    {
        if (_deskInfoExe is null)
        {
            return;
        }

        try
        {
            ProcessStartInfo psi = new()
            {
                FileName = _deskInfoExe,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            Process.Start(psi);
        }
        catch
        {
            // DeskInfo 실행 실패는 앱 동작에 영향을 주지 않도록 무시.
        }
    }
}
