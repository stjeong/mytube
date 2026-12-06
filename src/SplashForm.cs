using System.Drawing;
using System.Drawing.Drawing2D;

namespace MyTube;

/// <summary>
/// 시작 시 메인 윈도우(WebView2 환경 생성 등)가 준비될 때까지 잠깐 표시하는
/// 로딩 스플래시. 불확정 진행 막대가 움직인다.
/// </summary>
/// <remarks>
/// PerMonitorV2: 자식 컨트롤 없이 직접 그리며, 모든 크기는 96 DPI 기준 논리값을
/// 현재 DPI로 환산해 쓴다. 창이 다른 배율 모니터에 생성되거나(OnHandleCreated)
/// 런타임에 DPI가 바뀌면(OnDpiChanged) 크기와 글꼴을 다시 계산한다.
/// </remarks>
internal sealed class SplashForm : Form
{
    // 96 DPI 기준 논리 레이아웃
    private const int LogicalWidth = 380;
    private const int LogicalHeight = 180;
    private const int LogicalMarginLeft = 28;
    private const int LogicalMarginRight = 28;
    private static readonly Rectangle LogicalTitle = new(28, 34, 320, 48);
    private static readonly Rectangle LogicalSubtitle = new(30, 86, 320, 24);
    private const int LogicalTrackTop = 138;
    private const int LogicalTrackHeight = 6;
    private const float TitlePt = 22f;
    private const float SubtitlePt = 10.5f;

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
    private readonly Color _accent = Color.FromArgb(90, 160, 255);
    private readonly Color _bg;
    private readonly Color _text;
    private readonly Color _sub;
    private readonly Color _border;
    private readonly Color _trackBg;
    private readonly FontFamily _family;

    private int _dpi;
    private Font? _titleFont;
    private Font? _subtitleFont;
    private double _pos = -0.2;

    public SplashForm(bool dark)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None; // 크기는 ApplyDpi에서 직접 계산
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        _bg = dark ? DarkPalette.Background : Color.White;
        _text = dark ? DarkPalette.Text : Color.FromArgb(28, 28, 28);
        _sub = dark ? Color.FromArgb(170, 170, 170) : Color.FromArgb(110, 110, 110);
        _border = dark ? DarkPalette.Border : Color.FromArgb(205, 205, 205);
        _trackBg = dark ? Color.FromArgb(58, 58, 58) : Color.FromArgb(225, 225, 225);
        _family = Font.FontFamily;
        BackColor = _bg;

        // 핸들이 없을 때는 폼의 DPI(주 모니터 기준)로 먼저 잡아 둔다.
        ApplyDpi(DeviceDpi);
    }

    protected override bool ShowWithoutActivation => true;

    private int S(int logical) => (int)Math.Round(logical * _dpi / 96.0);

    private void ApplyDpi(int dpi)
    {
        _dpi = dpi;

        _titleFont?.Dispose();
        _subtitleFont?.Dispose();
        // 포인트 → 픽셀을 직접 환산해 WinForms의 자동 글꼴 배율과 겹치지 않게 한다.
        _titleFont = new Font(_family, TitlePt * dpi / 72f, FontStyle.Bold, GraphicsUnit.Pixel);
        _subtitleFont = new Font(_family, SubtitlePt * dpi / 72f, FontStyle.Regular, GraphicsUnit.Pixel);

        ClientSize = new Size(S(LogicalWidth), S(LogicalHeight));
        Invalidate();
    }

    private void CenterOn(Rectangle area)
    {
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // 주 모니터와 배율이 다른 모니터에 생성되면 WM_DPICHANGED가 오지 않으므로 여기서 맞춘다.
        if (DeviceDpi != _dpi)
        {
            Point center = new(Left + Width / 2, Top + Height / 2);
            ApplyDpi(DeviceDpi);
            CenterOn(Screen.FromPoint(center).WorkingArea);
        }
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e); // 창을 제안된 사각형으로 옮긴다.

        Rectangle suggested = e.SuggestedRectangle;
        ApplyDpi(e.DeviceDpiNew);
        CenterOn(suggested); // 제안 사각형의 중심을 유지
    }

    private Rectangle TrackRect =>
        new(S(LogicalMarginLeft), S(LogicalTrackTop),
            Math.Max(1, ClientSize.Width - S(LogicalMarginLeft) - S(LogicalMarginRight)),
            Math.Max(1, S(LogicalTrackHeight)));

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _timer.Tick += (_, _) =>
        {
            _pos += 0.018;
            if (_pos > 1.2)
            {
                _pos = -0.2;
            }

            Invalidate(TrackRect);
        };
        _timer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle client = ClientRectangle;

        // 1px 테두리(배율과 무관하게 물리 1px)
        g.Clear(_bg);
        using (Pen pen = new(_border))
        {
            g.DrawRectangle(pen, 0, 0, client.Width - 1, client.Height - 1);
        }

        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                      TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, "MyTube", _titleFont, ScaleRect(LogicalTitle), _text, _bg, flags);
        TextRenderer.DrawText(g, "로딩 중...", _subtitleFont, ScaleRect(LogicalSubtitle), _sub, _bg, flags);

        Rectangle track = TrackRect;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (SolidBrush trackBrush = new(_trackBg))
        {
            g.FillRectangle(trackBrush, track);
        }

        int segW = (int)(track.Width * 0.35);
        int x = (int)(_pos * (track.Width + segW) - segW);
        Rectangle seg = Rectangle.Intersect(track, new Rectangle(track.Left + x, track.Top, segW, track.Height));
        if (!seg.IsEmpty)
        {
            using SolidBrush segBrush = new(_accent);
            g.FillRectangle(segBrush, seg);
        }
    }

    private Rectangle ScaleRect(Rectangle r) => new(S(r.X), S(r.Y), S(r.Width), S(r.Height));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _titleFont?.Dispose();
            _subtitleFont?.Dispose();
        }

        base.Dispose(disposing);
    }
}
