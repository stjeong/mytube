using FFmpeg.AutoGen;
using System.Text;

namespace MyTube;

internal static class FfmpegHelper
{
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
