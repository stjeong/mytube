using System.Drawing;
using System.Runtime.InteropServices;

namespace MyTube;

/// <summary>
/// Windows 작업 표시줄의 창 미리보기(썸네일)에 미디어 제어 버튼을 추가한다.
/// "Windows Media Player"처럼 이전 / 재생·일시정지(토글) / 다음 버튼을 제공한다.
/// ITaskbarList3::ThumbBar* API를 사용하며, 창마다 하나씩 둔다.
/// </summary>
internal sealed class TaskbarMediaButtons : IDisposable
{
    public const int ID_PREV = 0;
    public const int ID_PLAYPAUSE = 1;
    public const int ID_NEXT = 2;

    private const int WM_COMMAND = 0x0111;
    private const int THBN_CLICKED = 0x1800;

    // 작업 표시줄 버튼이 생성(또는 explorer 재시작으로 재생성)되면 이 메시지가 온다.
    public static readonly int WM_TaskbarButtonCreated = RegisterWindowMessage("TaskbarButtonCreated");

    private readonly IntPtr _hwnd;
    private readonly Action _onPrev;
    private readonly Action _onPlayPause;
    private readonly Action _onNext;

    private ITaskbarList3? _taskbar;
    private bool _added;
    private bool _isPlaying;

    private readonly IntPtr _iconPrev;
    private readonly IntPtr _iconPlay;
    private readonly IntPtr _iconPause;
    private readonly IntPtr _iconNext;

    public TaskbarMediaButtons(IntPtr hwnd, Action onPrev, Action onPlayPause, Action onNext)
    {
        _hwnd = hwnd;
        _onPrev = onPrev;
        _onPlayPause = onPlayPause;
        _onNext = onNext;

        _iconPrev = CreateGlyphIcon(DrawPrev);
        _iconPlay = CreateGlyphIcon(DrawPlay);
        _iconPause = CreateGlyphIcon(DrawPause);
        _iconNext = CreateGlyphIcon(DrawNext);
    }

    /// <summary>
    /// 창의 WndProc에서 호출한다. 작업 표시줄 버튼 생성/클릭 메시지를 처리하면 true.
    /// </summary>
    public bool HandleMessage(ref System.Windows.Forms.Message m)
    {
        if (m.Msg == WM_TaskbarButtonCreated)
        {
            EnsureAdded();
            return true;
        }

        if (m.Msg == WM_COMMAND)
        {
            long wp = m.WParam.ToInt64();
            int notify = (int)((wp >> 16) & 0xFFFF);
            if (notify == THBN_CLICKED)
            {
                int id = (int)(wp & 0xFFFF);
                switch (id)
                {
                    case ID_PREV: _onPrev(); break;
                    case ID_PLAYPAUSE: _onPlayPause(); break;
                    case ID_NEXT: _onNext(); break;
                }

                return true;
            }
        }

        return false;
    }

    /// <summary>재생/일시정지 상태를 반영해 가운데 버튼 아이콘을 토글한다.</summary>
    public void SetPlaying(bool playing)
    {
        if (_isPlaying == playing)
        {
            return;
        }

        _isPlaying = playing;
        if (_added && _taskbar is not null)
        {
            _taskbar.ThumbBarUpdateButtons(_hwnd, 3, BuildButtons());
        }
    }

    private void EnsureAdded()
    {
        try
        {
            if (_taskbar is null)
            {
                Type? type = Type.GetTypeFromCLSID(CLSID_TaskbarList);
                if (type is null)
                {
                    return;
                }

                _taskbar = (ITaskbarList3)Activator.CreateInstance(type)!;
            }

            _taskbar.HrInit();

            if (!_added)
            {
                _taskbar.ThumbBarAddButtons(_hwnd, 3, BuildButtons());
                _added = true;
            }
            else
            {
                // explorer 재시작 등으로 버튼이 재생성된 경우 최신 상태로 갱신.
                _taskbar.ThumbBarUpdateButtons(_hwnd, 3, BuildButtons());
            }
        }
        catch
        {
            // 작업 표시줄 API 사용 불가 환경은 조용히 무시.
        }
    }

    private THUMBBUTTON[] BuildButtons()
    {
        return new[]
        {
            MakeButton(ID_PREV, _iconPrev, "이전"),
            MakeButton(ID_PLAYPAUSE, _isPlaying ? _iconPause : _iconPlay, _isPlaying ? "일시정지" : "재생"),
            MakeButton(ID_NEXT, _iconNext, "다음"),
        };
    }

    private static THUMBBUTTON MakeButton(int id, IntPtr icon, string tip) => new()
    {
        dwMask = THUMBBUTTONMASK.THB_ICON | THUMBBUTTONMASK.THB_TOOLTIP | THUMBBUTTONMASK.THB_FLAGS,
        iId = (uint)id,
        hIcon = icon,
        szTip = tip,
        dwFlags = THUMBBUTTONFLAGS.THBF_ENABLED,
    };

    // ===== 아이콘 그리기(16x16 흰색 글리프) =====

    private static IntPtr CreateGlyphIcon(Action<Graphics> draw)
    {
        using Bitmap bmp = new(16, 16);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            draw(g);
        }

        return bmp.GetHicon(); // Dispose 시 DestroyIcon으로 해제
    }

    private static readonly Brush Glyph = new SolidBrush(Color.FromArgb(240, 240, 240));

    private static void DrawPlay(Graphics g) =>
        g.FillPolygon(Glyph, new[] { new PointF(4, 3), new PointF(4, 13), new PointF(13, 8) });

    private static void DrawPause(Graphics g)
    {
        g.FillRectangle(Glyph, 4, 3, 3, 10);
        g.FillRectangle(Glyph, 9, 3, 3, 10);
    }

    private static void DrawNext(Graphics g)
    {
        g.FillPolygon(Glyph, new[] { new PointF(4, 3), new PointF(4, 13), new PointF(11, 8) });
        g.FillRectangle(Glyph, 11, 3, 2, 10);
    }

    private static void DrawPrev(Graphics g)
    {
        g.FillRectangle(Glyph, 3, 3, 2, 10);
        g.FillPolygon(Glyph, new[] { new PointF(12, 3), new PointF(12, 13), new PointF(5, 8) });
    }

    public void Dispose()
    {
        foreach (IntPtr h in new[] { _iconPrev, _iconPlay, _iconPause, _iconNext })
        {
            if (h != IntPtr.Zero)
            {
                DestroyIcon(h);
            }
        }

        if (_taskbar is not null)
        {
            Marshal.ReleaseComObject(_taskbar);
            _taskbar = null;
        }
    }

    // ===== P/Invoke & COM =====

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string lpString);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct THUMBBUTTON
    {
        public THUMBBUTTONMASK dwMask;
        public uint iId;
        public uint iBitmap;
        public IntPtr hIcon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szTip;

        public THUMBBUTTONFLAGS dwFlags;
    }

    [Flags]
    private enum THUMBBUTTONMASK : uint
    {
        THB_BITMAP = 0x1,
        THB_ICON = 0x2,
        THB_TOOLTIP = 0x4,
        THB_FLAGS = 0x8,
    }

    [Flags]
    private enum THUMBBUTTONFLAGS : uint
    {
        THBF_ENABLED = 0x0,
        THBF_DISABLED = 0x1,
        THBF_DISMISSONCLICK = 0x2,
        THBF_NOBACKGROUND = 0x4,
        THBF_HIDDEN = 0x8,
        THBF_NONINTERACTIVE = 0x10,
    }

    private static readonly Guid CLSID_TaskbarList = new("56FDF344-FD6D-11d0-958A-006097C9A090");

    [ComImport]
    [Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList3
    {
        // ITaskbarList
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);

        // ITaskbarList2
        void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fFullscreen);

        // ITaskbarList3
        void SetProgressValue(IntPtr hwnd, ulong ullCompleted, ulong ullTotal);
        void SetProgressState(IntPtr hwnd, int tbpFlags);
        void RegisterTab(IntPtr hwndTab, IntPtr hwndMDI);
        void UnregisterTab(IntPtr hwndTab);
        void SetTabOrder(IntPtr hwndTab, IntPtr hwndInsertBefore);
        void SetTabActive(IntPtr hwndTab, IntPtr hwndMDI, uint dwReserved);

        [PreserveSig]
        int ThumbBarAddButtons(IntPtr hwnd, uint cButtons,
            [MarshalAs(UnmanagedType.LPArray)] THUMBBUTTON[] pButtons);

        [PreserveSig]
        int ThumbBarUpdateButtons(IntPtr hwnd, uint cButtons,
            [MarshalAs(UnmanagedType.LPArray)] THUMBBUTTON[] pButtons);

        void ThumbBarSetImageList(IntPtr hwnd, IntPtr himl);
        void SetOverlayIcon(IntPtr hwnd, IntPtr hIcon, [MarshalAs(UnmanagedType.LPWStr)] string pszDescription);
        void SetThumbnailTooltip(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string pszTip);
        void SetThumbnailClip(IntPtr hwnd, IntPtr prcClip);
    }
}
