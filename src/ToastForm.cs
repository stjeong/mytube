using System.Drawing;

namespace MyTube;

/// <summary>
/// 비차단 토스트 알림. 소유 폼(메인 창) 우하단에 포커스를 뺏지 않고 떠서
/// 몇 초 후 페이드아웃되며 자동으로 닫힌다. WebView2(윈도우드 컨트롤) 위에
/// 보이도록 소유된 최상위 폼으로 구현한다.
/// </summary>
internal sealed class ToastForm : Form
{
    private const int MarginPx = 18;
    private const int TimeoutMs = 3600;
    private const int TickMs = 60;
    private const int FadeMs = 450;

    private static ToastForm? _current;

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = TickMs };
    private int _remaining = TimeoutMs;

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_EX_NOACTIVATE = 0x08000000;
            const int WS_EX_TOOLWINDOW = 0x00000080;
            const int WS_EX_TOPMOST = 0x00000008;
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
            return cp;
        }
    }

    public static void Show(Form owner, string title, string body, bool dark)
    {
        // 이전 토스트가 떠 있으면 교체.
        _current?.Close();

        ToastForm toast = new(title, body, dark);
        _current = toast;
        toast.FormClosed += (_, _) =>
        {
            if (_current == toast)
            {
                _current = null;
            }
        };

        toast.Show(owner); // 소유 폼 위에 표시(앱 종료 시 함께 닫힘, 비활성화).
        toast._timer.Start();
    }

    private ToastForm(string title, string body, bool dark)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.Manual;
        Opacity = 0; // 위치 확정 전 깜빡임 방지
        Padding = new Padding(1); // 1px 테두리

        Color surface = dark ? DarkPalette.Surface : Color.White;
        Color text = dark ? DarkPalette.Text : Color.FromArgb(28, 28, 28);
        Color subtle = dark ? Color.FromArgb(180, 180, 180) : Color.FromArgb(96, 96, 96);
        Color borderColor = dark ? DarkPalette.Border : Color.FromArgb(205, 205, 205);
        Color accentColor = Color.FromArgb(76, 175, 80); // 성공(초록)

        BackColor = borderColor;

        Panel content = new()
        {
            Dock = DockStyle.Fill,
            BackColor = surface,
            Padding = new Padding(16, 12, 18, 12)
        };

        Label bodyLabel = new()
        {
            Dock = DockStyle.Fill,
            Text = body,
            ForeColor = subtle,
            BackColor = surface,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.TopLeft
        };

        Label titleLabel = new()
        {
            Dock = DockStyle.Top,
            Height = 24,
            Text = title,
            ForeColor = text,
            BackColor = surface,
            Font = new Font(Font.FontFamily, 10.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        content.Controls.Add(bodyLabel);
        content.Controls.Add(titleLabel);

        Panel accent = new()
        {
            Dock = DockStyle.Left,
            Width = 4,
            BackColor = accentColor
        };

        Controls.Add(content);
        Controls.Add(accent);

        ClientSize = new Size(340, 86);

        // 어디를 클릭하든 즉시 닫기.
        Click += (_, _) => Close();
        foreach (Control c in AllControls(this))
        {
            c.Click += (_, _) => Close();
        }

        _timer.Tick += Timer_Tick;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        PositionToOwner();
        Opacity = 0.97;
    }

    private void PositionToOwner()
    {
        Rectangle area;
        if (Owner is { Visible: true, WindowState: not FormWindowState.Minimized })
        {
            area = Owner.Bounds;
        }
        else
        {
            area = Screen.FromPoint(Cursor.Position).WorkingArea;
        }

        int x = area.Right - Width - MarginPx;
        int y = area.Bottom - Height - MarginPx;
        Location = new Point(x, y);
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        _remaining -= TickMs;
        if (_remaining <= FadeMs)
        {
            Opacity = Math.Max(0, 0.97 * _remaining / FadeMs);
        }

        if (_remaining <= 0)
        {
            _timer.Stop();
            Close();
        }
    }

    private static IEnumerable<Control> AllControls(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control grand in AllControls(child))
            {
                yield return grand;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
        }

        base.Dispose(disposing);
    }
}
