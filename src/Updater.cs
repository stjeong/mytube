using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace MyTube;

/// <summary>
/// GitHub 릴리스에서 최신 버전을 확인하고, 더 새 버전이 있으면 MSIX를 내려받아 설치 관리자를 실행한다.
/// </summary>
internal static class Updater
{
    private const string Owner = "stjeong";
    private const string Repo = "mytube";
    private const string LatestApiUrl = "https://api.github.com/repos/" + Owner + "/" + Repo + "/releases/latest";
    private const string UserAgent = "MyTube-Updater"; // GitHub API는 User-Agent 필수(개인정보 미포함)

    private sealed record AssetInfo(string Name, string Url);
    private sealed record ReleaseInfo(Version Version, string Tag, string HtmlUrl, List<AssetInfo> Assets);

    public static async Task CheckAndUpdateAsync(IWin32Window owner, bool dark)
    {
        ReleaseInfo? rel;
        try
        {
            rel = await FetchLatestAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "업데이트 정보를 가져오지 못했습니다.\n\n" + ex.Message,
                "업데이트", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (rel is null)
        {
            MessageBox.Show(owner, "게시된 릴리스가 아직 없습니다.",
                "업데이트", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Version current = CurrentVersion();
        if (rel.Version <= current)
        {
            MessageBox.Show(owner, $"이미 최신 버전입니다. (현재 v{current.ToString(3)})",
                "업데이트", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        DialogResult ans = MessageBox.Show(owner,
            $"새 버전 v{rel.Version.ToString(3)} 이(가) 있습니다. (현재 v{current.ToString(3)})\n\n지금 다운로드하여 설치하시겠습니까?",
            "업데이트", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (ans != DialogResult.Yes)
        {
            return;
        }

        string dir = Path.Combine(Path.GetTempPath(), "MyTubeUpdate");
        try
        {
            Directory.CreateDirectory(dir);
        }
        catch
        {
            // 무시하고 아래에서 실패 처리.
        }

        // MSIX로 설치되어 실행 중이면 MSIX로, 그 외(ZIP/단독 실행)면 ZIP으로 업데이트.
        if (IsPackaged())
        {
            await InstallFromMsixAsync(owner, rel, dir, dark);
        }
        else
        {
            await InstallFromZipAsync(owner, rel, dir, dark);
        }
    }

    /// <summary>
    /// 백그라운드 확인용. 더 새 릴리스가 있으면 그 버전 문자열("1.0.60")을,
    /// 없거나 확인에 실패하면 null을 반환한다(예외를 던지지 않음).
    /// </summary>
    public static async Task<string?> GetNewerVersionAsync()
    {
        try
        {
            ReleaseInfo? rel = await FetchLatestAsync();
            if (rel is null)
            {
                return null;
            }

            return rel.Version > CurrentVersion() ? rel.Version.ToString(3) : null;
        }
        catch
        {
            return null; // 네트워크 오류 등은 조용히 무시.
        }
    }

    // ===== MSIX 설치(패키지 앱) =====

    private static async Task InstallFromMsixAsync(IWin32Window owner, ReleaseInfo rel, string dir, bool dark)
    {
        AssetInfo? msix = rel.Assets.FirstOrDefault(a => a.Name.EndsWith(".msix", StringComparison.OrdinalIgnoreCase));
        AssetInfo? cer = rel.Assets.FirstOrDefault(a => a.Name.EndsWith(".cer", StringComparison.OrdinalIgnoreCase));

        if (msix is null)
        {
            MessageBox.Show(owner, "설치 파일(MSIX)을 찾을 수 없습니다. 릴리스 페이지를 엽니다.",
                "업데이트", MessageBoxButtons.OK, MessageBoxIcon.Information);
            OpenUrl(rel.HtmlUrl);
            return;
        }

        string msixPath = Path.Combine(dir, msix.Name);
        bool ok = await DownloadProgressForm.RunAsync(owner, msix.Url, msixPath,
            $"v{rel.Version.ToString(3)} 설치 파일 다운로드 중...", dark);
        if (!ok)
        {
            return;
        }

        string? cerPath = null;
        if (cer is not null)
        {
            cerPath = Path.Combine(dir, cer.Name);
            bool cerOk = await DownloadProgressForm.RunAsync(owner, cer.Url, cerPath, "인증서 다운로드 중...", dark);
            if (!cerOk)
            {
                cerPath = null;
            }
        }

        string msg = "설치 관리자를 실행합니다. 안내에 따라 설치를 완료하세요.";
        if (cerPath is not null)
        {
            msg += "\n\n※ 이 패키지는 자체 서명되어 있습니다. 설치가 거부되면 함께 받은 인증서\n   "
                 + Path.GetFileName(cerPath)
                 + "\n   를 '로컬 컴퓨터 > 신뢰할 수 있는 사람'에 설치한 뒤 다시 시도하세요.";
        }

        MessageBox.Show(owner, msg, "업데이트", MessageBoxButtons.OK, MessageBoxIcon.Information);

        try
        {
            Process.Start(new ProcessStartInfo(msixPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner,
                "설치 관리자를 실행하지 못했습니다. 아래 위치의 파일을 직접 실행하세요.\n\n" + msixPath + "\n\n" + ex.Message,
                "업데이트", MessageBoxButtons.OK, MessageBoxIcon.Error);
            OpenUrl(dir);
        }
    }

    // ===== ZIP 설치(단독 실행본) =====

    private static async Task InstallFromZipAsync(IWin32Window owner, ReleaseInfo rel, string dir, bool dark)
    {
        AssetInfo? zip = rel.Assets.FirstOrDefault(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
        if (zip is null)
        {
            MessageBox.Show(owner, "설치 파일(ZIP)을 찾을 수 없습니다. 릴리스 페이지를 엽니다.",
                "업데이트", MessageBoxButtons.OK, MessageBoxIcon.Information);
            OpenUrl(rel.HtmlUrl);
            return;
        }

        string zipPath = Path.Combine(dir, zip.Name);
        bool ok = await DownloadProgressForm.RunAsync(owner, zip.Url, zipPath,
            $"v{rel.Version.ToString(3)} 업데이트 다운로드 중...", dark);
        if (!ok)
        {
            return;
        }

        string extractDir = Path.Combine(dir, "extract");
        try
        {
            if (Directory.Exists(extractDir))
            {
                Directory.Delete(extractDir, recursive: true);
            }

            ZipFile.ExtractToDirectory(zipPath, extractDir);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "다운로드한 파일의 압축을 풀지 못했습니다.\n\n" + ex.Message,
                "업데이트", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        string installDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        string exePath = Environment.ProcessPath ?? Path.Combine(installDir, "MyTube.exe");

        DialogResult go = MessageBox.Show(owner,
            $"업데이트를 적용하려면 MyTube를 종료한 뒤 파일을 교체하고 다시 시작합니다.\n\n설치 위치: {installDir}\n\n지금 진행하시겠습니까?",
            "업데이트", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        if (go != DialogResult.OK)
        {
            return;
        }

        // 실행 중인 exe는 스스로 덮어쓸 수 없으므로, 종료를 기다렸다가 교체·재시작하는 보조 스크립트를 띄운다.
        string scriptPath = Path.Combine(dir, "apply-update.ps1");
        string script =
            "param([int]$ProcId,[string]$Src,[string]$Dest,[string]$Exe)\r\n" +
            "try { Wait-Process -Id $ProcId -Timeout 60 -ErrorAction SilentlyContinue } catch {}\r\n" +
            "Start-Sleep -Milliseconds 800\r\n" +
            "robocopy $Src $Dest /E /R:3 /W:1 /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null\r\n" +
            "Start-Process -FilePath $Exe\r\n";

        try
        {
            File.WriteAllText(scriptPath, script);

            ProcessStartInfo psi = new()
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{scriptPath}\" " +
                            $"-ProcId {Environment.ProcessId} -Src \"{extractDir}\" -Dest \"{installDir}\" -Exe \"{exePath}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner,
                "업데이트 적용을 시작하지 못했습니다. 아래 폴더의 파일을 수동으로 복사하세요.\n\n" + extractDir + "\n\n" + ex.Message,
                "업데이트", MessageBoxButtons.OK, MessageBoxIcon.Error);
            OpenUrl(extractDir);
            return;
        }

        // 보조 스크립트가 파일을 교체할 수 있도록 현재 앱을 종료한다.
        Application.Exit();
    }

    /// <summary>MSIX 등 패키지(AppX) 컨텍스트에서 실행 중인지 여부.</summary>
    private static bool IsPackaged()
    {
        try
        {
            int len = 0;
            int rc = GetCurrentPackageFullName(ref len, null);
            const int APPMODEL_ERROR_NO_PACKAGE = 15700;
            return rc != APPMODEL_ERROR_NO_PACKAGE;
        }
        catch
        {
            return false; // API 미지원 등 → 비패키지로 간주
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, System.Text.StringBuilder? packageFullName);

    private static async Task<ReleaseInfo?> FetchLatestAsync()
    {
        using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

        using HttpResponseMessage resp = await http.GetAsync(LatestApiUrl);
        if (resp.StatusCode == HttpStatusCode.NotFound)
        {
            return null; // 릴리스 없음
        }

        resp.EnsureSuccessStatusCode();
        string json = await resp.Content.ReadAsStringAsync();

        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        string tag = root.TryGetProperty("tag_name", out JsonElement t) ? (t.GetString() ?? string.Empty) : string.Empty;
        string htmlUrl = root.TryGetProperty("html_url", out JsonElement h) ? (h.GetString() ?? string.Empty) : string.Empty;

        List<AssetInfo> assets = new();
        if (root.TryGetProperty("assets", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement a in arr.EnumerateArray())
            {
                string name = a.TryGetProperty("name", out JsonElement n) ? (n.GetString() ?? string.Empty) : string.Empty;
                string url = a.TryGetProperty("browser_download_url", out JsonElement u) ? (u.GetString() ?? string.Empty) : string.Empty;
                if (name.Length > 0 && url.Length > 0)
                {
                    assets.Add(new AssetInfo(name, url));
                }
            }
        }

        return new ReleaseInfo(ParseVersion(tag), tag, htmlUrl, assets);
    }

    /// <summary>"v1.0.38" / "1.0.38" 등을 4자리 Version으로 파싱한다.</summary>
    private static Version ParseVersion(string tag)
    {
        string s = tag.TrimStart('v', 'V').Trim();
        string[] parts = s.Split('.', StringSplitOptions.RemoveEmptyEntries);
        int[] n = new int[4];
        for (int i = 0; i < 4 && i < parts.Length; i++)
        {
            int.TryParse(parts[i], out n[i]);
        }

        return new Version(n[0], n[1], n[2], n[3]);
    }

    private static Version CurrentVersion()
    {
        Version v = typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build), 0);
    }

    private static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // 무시.
        }
    }
}
