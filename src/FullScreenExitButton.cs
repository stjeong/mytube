using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MyTube;

/// <summary>
/// 전체 화면에서 마우스가 화면 상단 끝에 닿으면 상단 가운데에 잠시 표시하는
/// '동그라미 안의 X' 버튼. 누르면 <see cref="ExitRequested"/>가 발생한다.
/// </summary>
/// <remarks>
/// 픽셀 단위 알파(UpdateLayeredWindow)로 그려 원 가장자리가 매끄럽고 영상 위에서도 자연스럽다.
/// PerMonitorV2: 표시할 때마다 소유 창의 DPI로 크기를 계산하고, DPI가 바뀌면 다시 그린다.
/// </remarks>
internal sealed class FullScreenExitButton : Form
{
    private const int LogicalSize = 48;     // 96 DPI 기준 지름
    private const int LogicalTopOffset = 16; // 화면 상단과의 간격
    private const int ShowMilliseconds = 5000;

    private readonly System.Windows.Forms.Timer _hideTimer = new() { Interval = ShowMilliseconds };
    private int _dpi = 96;
    private bool _hover;

    public event EventHandler? ExitRequested;

    public FullScreenExitButton()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Cursor = Cursors.Hand;

        _hideTimer.Tick += (_, _) =>
        {
            // 마우스가 올라가 있는 동안은 숨기지 않는다(떠나면 타이머 재시작).
            if (!_hover)
            {
                HideButton();
            }
        };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    private int S(int logical) => (int)Math.Round(logical * _dpi / 96.0);

    /// <summary>소유 창(전체 화면) 상단 가운데에 표시하고 5초 타이머를 다시 시작한다.</summary>
    public void ShowOn(Form owner)
    {
        if (Owner != owner)
        {
            Owner = owner;
        }

        _dpi = owner.DeviceDpi;
        PlaceOn(owner.Bounds);

        if (!IsHandleCreated)
        {
            CreateHandle();
        }

        Render(); // 레이어드 창은 첫 UpdateLayeredWindow 전에는 보이지 않으므로 먼저 그린다.
        if (!Visible)
        {
            Show(owner);
        }

        _hideTimer.Stop();
        _hideTimer.Start();
    }

    public void HideButton()
    {
        _hideTimer.Stop();
        _hover = false;
        if (Visible)
        {
            Hide();
        }
    }

    private void PlaceOn(Rectangle area)
    {
        int size = S(LogicalSize);
        Bounds = new Rectangle(area.Left + (area.Width - size) / 2, area.Top + S(LogicalTopOffset), size, size);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        _dpi = e.DeviceDpiNew;
        PlaceOn(Owner?.Bounds ?? e.SuggestedRectangle);
        Render();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Render();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Render();
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location))
        {
            HideButton();
            ExitRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void WndProc(ref Message m)
    {
        // 클릭해도 활성화되지 않게 해서 메인 창(WebView2)의 포커스를 유지한다.
        if (m.Msg == WM_MOUSEACTIVATE)
        {
            m.Result = MA_NOACTIVATE;
            return;
        }

        base.WndProc(ref m);
    }

    private void Render()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        int size = Math.Max(1, Width);
        using Bitmap bmp = new(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            float stroke = Math.Max(1.5f, size / 24f);
            RectangleF circle = new(stroke / 2, stroke / 2, size - stroke - 1, size - stroke - 1);

            using (SolidBrush fill = new(_hover ? Color.FromArgb(230, 200, 40, 40) : Color.FromArgb(180, 20, 20, 20)))
            {
                g.FillEllipse(fill, circle);
            }

            using (Pen ring = new(Color.FromArgb(220, 255, 255, 255), stroke))
            {
                g.DrawEllipse(ring, circle);
            }

            float inset = size * 0.34f;
            using Pen x = new(Color.White, Math.Max(2f, size / 14f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(x, inset, inset, size - inset, size - inset);
            g.DrawLine(x, size - inset, inset, inset, size - inset);
        }

        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr oldBitmap = SelectObject(memDc, hBitmap);
        try
        {
            POINT dst = new() { X = Left, Y = Top };
            SIZE sz = new() { Cx = size, Cy = size };
            POINT src = new();
            BLENDFUNCTION blend = new() { BlendOp = AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            UpdateLayeredWindow(Handle, screenDc, ref dst, ref sz, memDc, ref src, 0, ref blend, ULW_ALPHA);
        }
        finally
        {
            SelectObject(memDc, oldBitmap);
            DeleteObject(hBitmap);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hideTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    // ===== Win32 =====

    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private static readonly IntPtr MA_NOACTIVATE = new(3);
    private const byte AC_SRC_OVER = 0x00;
    private const byte AC_SRC_ALPHA = 0x01;
    private const int ULW_ALPHA = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int Cx;
        public int Cy;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);
}
