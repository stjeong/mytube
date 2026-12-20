using System.Drawing;
using System.Runtime.InteropServices;

namespace MyTube;

/// <summary>
/// DWM(Desktop Window Manager) 속성으로 창의 타이틀 바(비클라이언트 영역)를
/// 라이트/다크로 전환한다. Windows 10 1809+ / Windows 11 지원.
/// </summary>
internal static class WindowTheme
{
    // 몰입형 다크 모드: 빌드 18985 이전엔 19, 이후엔 20을 사용.
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    // Windows 11(빌드 22000+)에서 캡션/텍스트 색을 직접 지정.
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;

    // 시스템 기본값으로 되돌리는 특수 COLORREF 값.
    private const int DWMWA_COLOR_DEFAULT = unchecked((int)0xFFFFFFFF);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd, int attribute, ref int pvAttribute, int cbAttribute);

    /// <summary>
    /// 지정한 창의 타이틀 바를 다크/라이트로 적용한다.
    /// 지원하지 않는 OS에서는 호출이 조용히 무시된다(HRESULT만 실패).
    /// </summary>
    public static void Apply(IntPtr handle, bool dark)
    {
        if (handle == IntPtr.Zero)
        {
            return;
        }

        // 1) 몰입형 다크 모드 토글 (신규 속성 실패 시 구버전 속성으로 폴백).
        int useDark = dark ? 1 : 0;
        if (DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE,
                ref useDark, sizeof(int)) != 0)
        {
            DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1,
                ref useDark, sizeof(int));
        }

        // 2) Windows 11: 캡션 색을 메뉴 배경과 동일하게 맞춰 이음새를 없앤다.
        //    (미지원 OS에서는 HRESULT만 실패하고 무시됨)
        int captionColor = dark ? ToColorRef(DarkPalette.Background) : DWMWA_COLOR_DEFAULT;
        DwmSetWindowAttribute(handle, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));

        int textColor = dark ? ToColorRef(DarkPalette.Text) : DWMWA_COLOR_DEFAULT;
        DwmSetWindowAttribute(handle, DWMWA_TEXT_COLOR, ref textColor, sizeof(int));
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);

    /// <summary>
    /// 컨트롤의 시스템 스크롤바(AutoScroll 등)를 다크/라이트로 적용한다.
    /// 스크롤바는 OS가 그리므로 BackColor로는 바뀌지 않는다. 핸들이 다시 만들어지면 다시 호출해야 한다.
    /// </summary>
    public static void ApplyScrollBars(Control control, bool dark)
    {
        if (control.IsHandleCreated)
        {
            SetWindowTheme(control.Handle, dark ? "DarkMode_Explorer" : null, null);
        }
    }

    /// <summary>Color를 Win32 COLORREF(0x00BBGGRR)로 변환.</summary>
    private static int ToColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);
}
