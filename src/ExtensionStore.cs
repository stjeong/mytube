using System.IO;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace MyTube;

/// <summary>
/// 설치한 브라우저 확장을 MyTube가 직접 보관·기억한다.
/// </summary>
/// <remarks>
/// WebView2의 AddBrowserExtensionAsync는 확장 폴더를 복사하지 않고 원래 경로를 그대로 참조한다.
/// Edge/Chrome 확장 폴더는 해당 브라우저가 업데이트하면서 지우거나 바꾸므로, 그 경로로 설치한 확장은
/// 재부팅 후 등 다음 실행 때 사라질 수 있다. 그래서
/// <list type="bullet">
/// <item>설치 시 확장 폴더를 %LOCALAPPDATA%\MyTube\Extensions\&lt;폴더&gt; 로 복사해 그 사본으로 설치하고,</item>
/// <item>설치 목록(ID·사본 폴더·사용 여부)을 extensions.json 에 기록해 두었다가,</item>
/// <item>앱 시작 시 WebView2 프로필에서 빠진 확장을 사본으로 다시 설치한다(<see cref="RestoreAsync"/>).</item>
/// </list>
/// </remarks>
internal static class ExtensionStore
{
    private sealed class Entry
    {
        public string Id { get; set; } = string.Empty;

        /// <summary>Root 아래 사본 폴더 이름.</summary>
        public string Folder { get; set; } = string.Empty;

        public bool Enabled { get; set; } = true;
    }

    private sealed class StoreFile
    {
        public List<Entry> Extensions { get; set; } = new();
    }

    private static string Root => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyTube", "Extensions");

    private static string FilePath => Path.Combine(Root, "extensions.json");

    private static StoreFile Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                StoreFile? file = JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(FilePath));
                if (file is not null)
                {
                    file.Extensions ??= new();
                    return file;
                }
            }
        }
        catch
        {
            // 손상 시 빈 목록.
        }

        return new StoreFile();
    }

    private static void Save(StoreFile file)
    {
        try
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // 저장 실패 무시.
        }
    }

    /// <summary>확장 폴더를 MyTube 보관 폴더로 복사한 뒤 그 사본으로 설치하고 기록한다.</summary>
    public static async Task<CoreWebView2BrowserExtension> InstallAsync(CoreWebView2Profile profile, string sourceFolder)
    {
        string folderName = Guid.NewGuid().ToString("N");
        string copy = Path.Combine(Root, folderName);
        CopyDirectory(sourceFolder, copy);

        CoreWebView2BrowserExtension ext;
        try
        {
            ext = await profile.AddBrowserExtensionAsync(copy);
        }
        catch
        {
            TryDeleteDirectory(copy);
            throw;
        }

        Record(ext.Id, folderName, ext.IsEnabled);
        return ext;
    }

    /// <summary>확장을 제거하고 기록과 사본 폴더도 지운다.</summary>
    public static async Task RemoveAsync(CoreWebView2BrowserExtension ext)
    {
        string id = ext.Id;
        await ext.RemoveAsync();

        StoreFile file = Load();
        foreach (Entry e in file.Extensions.Where(e => e.Id == id).ToList())
        {
            file.Extensions.Remove(e);
            TryDeleteDirectory(Path.Combine(Root, e.Folder));
        }

        Save(file);
    }

    /// <summary>사용/사용 안 함 상태를 기록한다(다시 설치할 때 그대로 되살린다).</summary>
    public static void SetEnabled(string id, bool enabled)
    {
        StoreFile file = Load();
        foreach (Entry e in file.Extensions.Where(e => e.Id == id))
        {
            e.Enabled = enabled;
        }

        Save(file);
    }

    /// <summary>
    /// 앱 시작 시 호출. 기록된 확장 중 프로필에서 빠진 것을 사본으로 다시 설치한다.
    /// 이전 버전에서 Edge/Chrome 폴더를 직접 참조해 설치한 확장은 사본으로 옮겨 기록한다.
    /// </summary>
    /// <returns>다시 설치(또는 옮겨 설치)한 확장 수.</returns>
    public static async Task<int> RestoreAsync(CoreWebView2Profile profile)
    {
        int changed = 0;
        StoreFile file = Load();

        IReadOnlyList<CoreWebView2BrowserExtension> installed = await profile.GetBrowserExtensionsAsync();
        HashSet<string> installedIds = new(installed.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);
        HashSet<string> recordedIds = new(file.Extensions.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);

        // 1) 기록돼 있는데 빠진 확장 → 사본으로 다시 설치.
        foreach (Entry entry in file.Extensions.ToList())
        {
            if (installedIds.Contains(entry.Id))
            {
                continue;
            }

            string folder = Path.Combine(Root, entry.Folder);
            if (!File.Exists(Path.Combine(folder, "manifest.json")))
            {
                file.Extensions.Remove(entry); // 사본마저 없으면 기록 정리
                continue;
            }

            try
            {
                CoreWebView2BrowserExtension ext = await profile.AddBrowserExtensionAsync(folder);
                if (!entry.Enabled && ext.IsEnabled)
                {
                    await ext.EnableAsync(false);
                }

                entry.Id = ext.Id;
                changed++;
            }
            catch
            {
                // 다음 실행 때 다시 시도.
            }
        }

        // 2) 기록이 없는 설치 확장(이전 버전에서 원본 경로로 설치) → Edge/Chrome 폴더에서 찾아 사본으로 옮긴다.
        foreach (CoreWebView2BrowserExtension ext in installed)
        {
            if (recordedIds.Contains(ext.Id))
            {
                continue;
            }

            string? source = FindBrowserExtensionFolder(ext.Id);
            if (source is null)
            {
                continue; // 직접 선택한 폴더 등 경로를 알 수 없는 경우는 그대로 둔다.
            }

            string folderName = Guid.NewGuid().ToString("N");
            string copy = Path.Combine(Root, folderName);
            try
            {
                bool enabled = ext.IsEnabled;
                CopyDirectory(source, copy);
                await ext.RemoveAsync();
                CoreWebView2BrowserExtension moved = await profile.AddBrowserExtensionAsync(copy);
                if (!enabled && moved.IsEnabled)
                {
                    await moved.EnableAsync(false);
                }

                file.Extensions.Add(new Entry { Id = moved.Id, Folder = folderName, Enabled = enabled });
                changed++;
            }
            catch
            {
                TryDeleteDirectory(copy);
            }
        }

        Save(file);
        return changed;
    }

    private static void Record(string id, string folderName, bool enabled)
    {
        StoreFile file = Load();

        // 같은 확장을 다시 설치한 경우 이전 사본은 지운다.
        foreach (Entry old in file.Extensions.Where(e => e.Id == id).ToList())
        {
            file.Extensions.Remove(old);
            if (!string.Equals(old.Folder, folderName, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteDirectory(Path.Combine(Root, old.Folder));
            }
        }

        file.Extensions.Add(new Entry { Id = id, Folder = folderName, Enabled = enabled });
        Save(file);
    }

    /// <summary>Edge/Chrome 모든 프로필의 Extensions\&lt;id&gt;\&lt;버전&gt; 중 최신 버전 폴더.</summary>
    private static string? FindBrowserExtensionFolder(string id)
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] roots =
        {
            Path.Combine(localAppData, "Microsoft", "Edge", "User Data"),
            Path.Combine(localAppData, "Google", "Chrome", "User Data")
        };

        string? best = null;
        Version? bestVer = null;
        foreach (string root in roots)
        {
            foreach (string profile in SafeDirs(root))
            {
                foreach (string verDir in SafeDirs(Path.Combine(profile, "Extensions", id)))
                {
                    if (!File.Exists(Path.Combine(verDir, "manifest.json")))
                    {
                        continue;
                    }

                    string name = Path.GetFileName(verDir);
                    int underscore = name.IndexOf('_');
                    Version ver = Version.TryParse(underscore > 0 ? name[..underscore] : name, out Version? v) ? v : new Version(0, 0);
                    if (bestVer is null || ver > bestVer)
                    {
                        best = verDir;
                        bestVer = ver;
                    }
                }
            }
        }

        return best;
    }

    private static IEnumerable<string> SafeDirs(string path)
    {
        try
        {
            return Directory.Exists(path) ? Directory.GetDirectories(path) : Array.Empty<string>();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }

        foreach (string dir in Directory.GetDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // 브라우저가 파일을 잡고 있는 등: 무시
        }
    }
}
