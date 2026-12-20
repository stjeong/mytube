using System.Runtime.InteropServices;
using System.Text;

namespace MyTube;

/// <summary>
/// DeskInfo에 MyTube 프로세스를 등록/해제한다. 대상 창 핸들은 DeskInfo가 보내는
/// WM_USER_SET_CURRENT_THEME 메시지의 lParam(= DeskInfo 창 HWND)에서 얻는다.
/// 전달은 DeskInfo가 정의한 WM_COPYDATA 규약을 사용한다.
///   CMD_ADD_PROGRAM(dwData=1): { "name": "MyTube", "pid": &lt;pid&gt; }
///   CMD_DEL_PROGRAM(dwData=2): { "pid": &lt;pid&gt; }
/// </summary>
internal static class DeskInfoIntegration
{
    private const string ProgramName = "MyTube";

    private const int WM_COPYDATA = 0x004A;
    private const int CMD_ADD_PROGRAM = 1;
    private const int CMD_DEL_PROGRAM = 2;

    private static IntPtr _deskInfoWindow; // WM_USER_SET_CURRENT_THEME의 lParam으로 받은 DeskInfo 창 핸들
    private static bool _added;            // 현재 DeskInfo 창에 add-program을 보냈는지

    /// <summary>
    /// DeskInfo 창 핸들을 알게 됐을 때(테마 메시지 수신 시) 호출. 처음이거나 창이 바뀌었으면
    /// WM_COPYDATA로 add-program을 보낸다.
    /// </summary>
    public static void OnDeskInfoWindowKnown(IntPtr deskInfoWindow)
    {
        if (deskInfoWindow == IntPtr.Zero)
        {
            return;
        }

        if (deskInfoWindow == _deskInfoWindow && _added)
        {
            return; // 같은 DeskInfo 창에 이미 등록됨.
        }

        _deskInfoWindow = deskInfoWindow;
        _added = SendCopyData(CMD_ADD_PROGRAM,
            $"{{\"name\":\"{ProgramName}\",\"pid\":{Environment.ProcessId}}}");
    }

    /// <summary>프로세스 종료 시 호출. DeskInfo 창을 알고 있으면 del-program을 보낸다.</summary>
    public static void OnExit()
    {
        if (_deskInfoWindow == IntPtr.Zero)
        {
            return;
        }

        SendCopyData(CMD_DEL_PROGRAM, $"{{\"pid\":{Environment.ProcessId}}}");
        _deskInfoWindow = IntPtr.Zero; // 중복 호출(마지막 창 닫힘, Main 종료) 시 한 번만 보낸다.
    }

    private static bool SendCopyData(int command, string json)
    {
        if (_deskInfoWindow == IntPtr.Zero || !IsWindow(_deskInfoWindow))
        {
            return false;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(json);
        IntPtr buffer = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, buffer, bytes.Length);
            COPYDATASTRUCT cds = new()
            {
                dwData = (IntPtr)command,
                cbData = bytes.Length,
                lpData = buffer,
            };

            IntPtr result = SendMessage(_deskInfoWindow, WM_COPYDATA, IntPtr.Zero, ref cds);
            return result != IntPtr.Zero; // DeskInfo는 성공 시 1, 실패 시 0을 반환.
        }
        catch
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT
    {
        public IntPtr dwData;
        public int cbData;
        public IntPtr lpData;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref COPYDATASTRUCT lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);
}
