using System.IO;
using System.Text.Json;

namespace MyTube;

/// <summary>
/// 종료 시 열려 있던 탭(주소)과 현재 탭을 기억해 다음 실행 때 복원한다.
/// %LOCALAPPDATA%\MyTube\session.json 에 저장한다.
/// </summary>
/// <remarks>
/// 창마다 따로 들고 있는 <see cref="AppSettings"/>와 섞이지 않도록 별도 파일로 둔다.
/// MyTube 창이 여러 개면 마지막으로 닫힌 창의 탭이 남는다.
/// </remarks>
internal sealed class SessionState
{
    /// <summary>탭 주소 목록(탭 순서대로).</summary>
    public List<string> Urls { get; set; } = new();

    /// <summary>현재(활성) 탭의 인덱스.</summary>
    public int ActiveIndex { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyTube",
        "session.json");

    /// <summary>저장된 세션을 읽는다. 없거나 손상되었으면 빈 세션을 반환한다.</summary>
    public static SessionState Load()
    {
        try
        {
            string path = FilePath;
            if (File.Exists(path))
            {
                SessionState? state = JsonSerializer.Deserialize<SessionState>(File.ReadAllText(path));
                if (state is not null)
                {
                    state.Urls ??= new();
                    state.Urls.RemoveAll(u => !IsRestorable(u));
                    state.ActiveIndex = Math.Clamp(state.ActiveIndex, 0, Math.Max(0, state.Urls.Count - 1));
                    return state;
                }
            }
        }
        catch
        {
            // 손상/권한 문제 등은 무시하고 빈 세션 사용.
        }

        return new SessionState();
    }

    /// <summary>세션을 저장한다. 실패는 치명적이지 않으므로 무시한다.</summary>
    public void Save()
    {
        try
        {
            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // 저장 실패 무시.
        }
    }

    /// <summary>다시 열 수 있는 주소(http/https)인지 여부.</summary>
    public static bool IsRestorable(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
