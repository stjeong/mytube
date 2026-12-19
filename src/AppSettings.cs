using System.IO;
using System.Text.Json;

namespace MyTube;

/// <summary>동영상 재생 방식.</summary>
internal enum PlaybackMode
{
    /// <summary>유튜브 기본 동작(플레이리스트면 다음 영상으로 진행). 간섭하지 않음.</summary>
    YouTube = 0,

    /// <summary>단일 재생. 현재 영상이 끝나면 다음으로 넘어가지 않음.</summary>
    Single = 1,

    /// <summary>단일 연속 재생. 현재 영상이 끝나면 현재 영상을 다시 재생(반복).</summary>
    SingleLoop = 2
}

/// <summary>테마 선택 방식.</summary>
internal enum ThemeMode
{
    /// <summary>밝은 테마 고정.</summary>
    Light = 0,

    /// <summary>다크 테마 고정.</summary>
    Dark = 1,

    /// <summary>기본: DeskInfo의 현재 테마 설정(WM_USER_GET/SET_CURRENT_THEME)을 따른다.</summary>
    Default = 2
}

/// <summary>
/// 앱 설정. %LOCALAPPDATA%\MyTube\settings.json 에 저장/복원된다.
/// </summary>
internal sealed class AppSettings
{
    /// <summary>테마 선택 방식(Light/Dark/기본). 기본값은 DeskInfo를 따르는 '기본'.</summary>
    public ThemeMode ThemeMode { get; set; } = ThemeMode.Default;

    /// <summary>마지막으로 적용된 다크 여부. 시작 시 테마 플래시 방지 및 '기본' 모드의 폴백 값으로 쓴다.</summary>
    public bool DarkTheme { get; set; }

    /// <summary>녹화 파일 기본 저장 디렉터리. 비어 있으면 저장 시 위치를 묻는다.</summary>
    public string? SaveDirectory { get; set; }

    /// <summary>녹화(webm) 저장 후 MP4로 자동 변환할지 여부.</summary>
    public bool ConvertToMp4 { get; set; }

    /// <summary>재생 모드. 기본값은 단일 재생(현재 영상이 끝나도 다음으로 넘어가지 않음).</summary>
    public PlaybackMode PlaybackMode { get; set; } = PlaybackMode.Single;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyTube",
        "settings.json");

    /// <summary>
    /// 저장된 설정을 읽는다. 파일이 없거나 손상된 경우 기본값을 반환한다.
    /// </summary>
    public static AppSettings Load()
    {
        try
        {
            string path = FilePath;
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                AppSettings? settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings is not null)
                {
                    return settings;
                }
            }
        }
        catch
        {
            // 손상/권한 문제 등은 무시하고 기본값 사용.
        }

        return new AppSettings();
    }

    /// <summary>
    /// 현재 설정을 파일로 저장한다. 저장 실패는 치명적이지 않으므로 무시한다.
    /// </summary>
    public void Save()
    {
        try
        {
            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string json = JsonSerializer.Serialize(
                this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json);
        }
        catch
        {
            // 저장 실패 무시.
        }
    }
}
