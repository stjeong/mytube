using FFmpeg.AutoGen;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace MyTube;

internal static class FfmpegHelper
{
    // 대용량 DLL을 압축해 배포하고 첫 실행 때 전개하기 위한 고정 대상.
    private const string PackedDllZipName = "avcodec-61.zip";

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
