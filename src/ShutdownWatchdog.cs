using System.Diagnostics;

namespace MyTube;

/// <summary>
/// 마지막 창이 닫힌 뒤에도 프로세스가 끝나지 않으면 강제로 끝낸다.
/// </summary>
/// <remarks>
/// UI 스레드의 마지막 창이 파괴될 때 Windows 텍스트 입력(TSF) 정리가 실행되는데, 이 과정이
/// 텍스트 입력 프로세스의 응답을 시간제한 없이 기다린다
/// (DestroyWindow → msctf!CThreadInputMgr::Deactivate → CoreMessaging!AlpcConnection::PingAndWait).
/// 응답이 오지 않으면 DestroyWindow가 돌아오지 않아 메시지 루프도 끝나지 않고, 창 없는 프로세스만 남는다.
/// OS 내부의 대기라 앱에서 취소할 수 없으므로, 저장할 것을 모두 저장한 시점에 감시를 시작한다.
/// </remarks>
internal static class ShutdownWatchdog
{
    private static int s_armed;

    /// <summary>
    /// <paramref name="timeout"/> 안에 프로세스가 정상 종료하지 않으면 강제 종료한다.
    /// 백그라운드 스레드라 정상 종료를 늦추지 않는다.
    /// </summary>
    public static void Arm(TimeSpan timeout)
    {
        if (Interlocked.Exchange(ref s_armed, 1) != 0)
        {
            return;
        }

        Thread thread = new(() =>
        {
            Thread.Sleep(timeout);

            // Environment.Exit는 DLL 정리 과정에서 다시 멈출 수 있으므로 바로 종료한다.
            using Process self = Process.GetCurrentProcess();
            self.Kill();
        })
        {
            IsBackground = true,
            Name = "ShutdownWatchdog"
        };
        thread.Start();
    }
}
