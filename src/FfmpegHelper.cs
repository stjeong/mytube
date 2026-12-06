using FFmpeg.AutoGen;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace MyTube;

internal static class FfmpegHelper
{
    // 대용량 DLL을 압축해 배포하고 첫 실행 때 전개하기 위한 고정 대상.
    private const string PackedDllZipName = "avcodec-61.zip";

    // ffmpeg 구성 요소를 받아올 GitHub 저장소 경로(lib 디렉터리)와 파일 목록.
    private const string RawBaseUrl = "https://raw.githubusercontent.com/stjeong/mytube/main/lib/";
    private static readonly string[] RequiredBinaries =
    {
        "avcodec-61.zip",   // 전개하면 avcodec-61.dll
        "avdevice-61.dll",
        "avfilter-10.dll",
        "avformat-61.dll",
        "avutil-59.dll",
        "postproc-58.dll",
        "swresample-5.dll",
        "swscale-8.dll",
    };

    /// <summary>
    /// 최초 실행 시 ffmpeg\bin 이 없거나 구성 요소가 빠져 있으면 GitHub 저장소에서 내려받는다.
    /// (배포 패키지에서 ffmpeg 디렉터리를 제외했기 때문.)
    /// </summary>
    public static void EnsureBinaries()
    {
        string binDir = Path.Combine(AppContext.BaseDirectory, "ffmpeg", "bin");
        if (BinariesPresent(binDir))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(binDir);
        }
        catch
        {
            return; // 쓰기 불가 등 → 포기(이후 MP4 변환 시 오류 안내)
        }

        // 이미 있는(또는 avcodec의 경우 전개된) 파일은 건너뛰고 없는 것만 받는다.
        List<(string Url, string Dest, string Label)> items = new();
        foreach (string name in RequiredBinaries)
        {
            string dest = Path.Combine(binDir, name);
            bool exists = File.Exists(dest)
                || (name.Equals(PackedDllZipName, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(Path.ChangeExtension(dest, ".dll")));
            if (!exists)
            {
                items.Add((RawBaseUrl + name, dest, name));
            }
        }

        if (items.Count == 0)
        {
            return;
        }

        bool dark = AppSettings.Load().DarkTheme;
        DownloadProgressForm.RunMulti(items, "FFmpeg 구성 요소 다운로드 중...", dark);
    }

    private static bool BinariesPresent(string binDir)
    {
        if (!Directory.Exists(binDir))
        {
            return false;
        }

        foreach (string name in RequiredBinaries)
        {
            if (name.Equals(PackedDllZipName, StringComparison.OrdinalIgnoreCase))
            {
                // avcodec은 .zip 또는 전개된 .dll 중 하나만 있으면 됨.
                bool haveZip = File.Exists(Path.Combine(binDir, name));
                bool haveDll = File.Exists(Path.Combine(binDir, Path.ChangeExtension(name, ".dll")));
                if (!haveZip && !haveDll)
                {
                    return false;
                }
            }
            else if (!File.Exists(Path.Combine(binDir, name)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 시작 시 ffmpeg\bin 의 avcodec-61.zip 을 정리한다.
    /// - 같은 이름의 .dll 이 이미 있으면 압축을 풀지 않고 .zip 만 삭제.
    /// - 없으면 .zip 이 있던 디렉터리에 압축을 풀고 .zip 을 삭제.
    /// </summary>
    public static void PrepareBinaries()
    {
        string binDir = Path.Combine(AppContext.BaseDirectory, "ffmpeg", "bin");
        string zip = Path.Combine(binDir, PackedDllZipName);
        if (!File.Exists(zip))
        {
            return;
        }

        try
        {
            string dll = Path.ChangeExtension(zip, ".dll");

            if (File.Exists(dll))
            {
                // 이미 전개된 .dll 이 있으므로 압축 해제 없이 .zip 만 제거.
                File.Delete(zip);
                return;
            }

            // zip 이 있던 디렉터리에 압축 해제 후 zip 제거.
            ZipFile.ExtractToDirectory(zip, binDir, overwriteFiles: true);
            File.Delete(zip);
        }
        catch
        {
            // 처리 실패는 앱 시작을 막지 않도록 무시.
        }
    }

    public static void RegisterBinaries()
    {
        string exeDir = AppContext.BaseDirectory;
        string candidate = System.IO.Path.Combine(exeDir, "ffmpeg", "bin");
        ffmpeg.RootPath = System.IO.Directory.Exists(candidate) ? candidate : exeDir;
        ffmpeg.avdevice_register_all();
    }

    public static unsafe string AvError(int errnum)
    {
        byte[] buf = new byte[ffmpeg.AV_ERROR_MAX_STRING_SIZE];
        
        fixed (byte* p = buf)
        {
            ffmpeg.av_strerror(errnum, p, (ulong)buf.Length);
        }

        return Encoding.UTF8.GetString(buf).TrimEnd('\0');
    }

    public static void Check(int ret, string context = "")
    {
        if (ret < 0)
        {
            throw new InvalidOperationException($"FFmpeg error in {context}: {AvError(ret)} ({ret})");
        }
    }
}
