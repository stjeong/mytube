using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MyTube;

/// <summary>
/// Claude API 키 저장소. %LOCALAPPDATA%\MyTube\claude.key 에 현재 Windows 사용자만 풀 수 있도록
/// DPAPI(CurrentUser)로 암호화해 저장한다.
/// </summary>
/// <remarks>
/// 창마다 따로 들고 있는 <see cref="AppSettings"/>에 두면 다른 창의 설정 저장이 키를 덮어쓸 수 있어 별도 파일로 둔다.
/// 호출할 때마다 파일에서 읽으므로 어느 창에서 바꿔도 바로 반영된다.
/// </remarks>
internal static class ClaudeConfig
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MyTube.ClaudeApiKey");

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyTube", "claude.key");

    /// <summary>저장된 API 키. 없거나 읽을 수 없으면 null.</summary>
    public static string? LoadApiKey()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }

            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser);
            string key = Encoding.UTF8.GetString(plain).Trim();
            return key.Length == 0 ? null : key;
        }
        catch
        {
            return null;
        }
    }

    public static bool HasApiKey => LoadApiKey() is not null;

    /// <summary>API 키를 저장한다. 빈 값이면 삭제한다.</summary>
    public static void SaveApiKey(string? apiKey)
    {
        string key = apiKey?.Trim() ?? string.Empty;
        if (key.Length == 0)
        {
            if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
            }

            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        byte[] cipher = ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Entropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(FilePath, cipher);
    }
}
