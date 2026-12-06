using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace MyTube;

/// <summary>
/// PerMonitorV2 DPI 테스트 하니스. 실제 다른 배율 모니터가 없을 때
/// WM_DPICHANGED 메시지를 합성해 보내 175% → 100% → 175% 라운드트립 후
/// 레이아웃이 복원되는지 검증한다. (전역 지침: 요청한 창에 대해서만 실행)
/// </summary>
internal static class DpiTest
{
    private const int WM_DPICHANGED = 0x02E0;
    private const int WM_DPICHANGED_BEFOREPARENT = 0x02E2;
    private const int WM_DPICHANGED_AFTERPARENT = 0x02E3;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr hWnd, int msg, IntPtr wParam, ref RECT lParam);

    public static int RunSettings(string? reportPath)
    {
        StringBuilder log = new();
        bool pass;

        try
        {
            AppSettings settings = new();
            using SettingsForm form = new(settings, dark: false);
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(120, 120);
            // 화면 깜빡임 최소화를 위해 거의 투명하게(레이아웃은 그대로 수행).
            form.Opacity = 0.02;
            form.Show();
            Application.DoEvents();

            log.AppendLine("=== SettingsForm DPI 라운드트립 테스트 (175% → 100% → 175%) ===");
            log.AppendLine($"초기 DeviceDpi={form.DeviceDpi}, ClientSize={form.ClientSize.Width}x{form.ClientSize.Height}");
            log.AppendLine();

            ChangeDpi(form, 168); // 175%
            var a = Snapshot(form);
            log.AppendLine($"[A] 175% 적용: DeviceDpi={form.DeviceDpi}, ClientSize={form.ClientSize.Width}x{form.ClientSize.Height}, 폰트높이={form.Font.Height}");

            ChangeDpi(form, 96); // 100%
            var b = Snapshot(form);
            log.AppendLine($"[B] 100% 적용: DeviceDpi={form.DeviceDpi}, ClientSize={form.ClientSize.Width}x{form.ClientSize.Height}, 폰트높이={form.Font.Height}");

            ChangeDpi(form, 168); // 175%
            var c = Snapshot(form);
            log.AppendLine($"[C] 175% 복귀: DeviceDpi={form.DeviceDpi}, ClientSize={form.ClientSize.Width}x{form.ClientSize.Height}, 폰트높이={form.Font.Height}");
            log.AppendLine();

            // 검증 1: DPI가 실제로 바뀌었는가(시뮬레이션이 동작했는지)
            bool dpiEngaged = a.Dpi == 168 && b.Dpi == 96 && c.Dpi == 168;
            log.AppendLine($"검증1 DPI 반영: A={a.Dpi} B={b.Dpi} C={c.Dpi} → {(dpiEngaged ? "OK" : "실패(시뮬레이션 미반영)")}");

            // 검증 2: 100%에서 레이아웃이 실제로 작아졌는가
            bool scaledDown = b.ClientW < a.ClientW && b.ClientH < a.ClientH;
            log.AppendLine($"검증2 100% 축소: A={a.ClientW}x{a.ClientH} → B={b.ClientW}x{b.ClientH} → {(scaledDown ? "OK" : "실패")}");

            // 검증 3: 라운드트립(A vs C) 레이아웃 복원 — 허용 오차 1px
            int maxDrift = 0;
            int driftCount = 0;
            StringBuilder drifts = new();
            foreach (var kv in a.Bounds)
            {
                Control ctrl = kv.Key;
                Rectangle ra = kv.Value;
                if (!c.Bounds.TryGetValue(ctrl, out Rectangle rc))
                {
                    continue;
                }

                int d = Math.Max(
                    Math.Max(Math.Abs(ra.X - rc.X), Math.Abs(ra.Y - rc.Y)),
                    Math.Max(Math.Abs(ra.Width - rc.Width), Math.Abs(ra.Height - rc.Height)));
                int fa = a.Fonts[ctrl];
                int fc = c.Fonts[ctrl];
                if (d > 1 || fa != fc)
                {
                    driftCount++;
                    drifts.AppendLine(
                        $"    - {Label(ctrl)}: A={Fmt(ra)} fh={fa}  C={Fmt(rc)} fh={fc}  (Δ={d}px)");
                }

                maxDrift = Math.Max(maxDrift, d);
            }

            bool restored = driftCount == 0;
            log.AppendLine($"검증3 라운드트립 복원: 컨트롤 {a.Bounds.Count}개, 최대 편차 {maxDrift}px, 불일치 {driftCount}개 → {(restored ? "OK" : "드리프트 발견")}");
            if (driftCount > 0)
            {
                log.Append(drifts);
            }

            log.AppendLine();
            pass = dpiEngaged && scaledDown && restored;
            log.AppendLine(pass ? "결과: PASS ✅" : "결과: FAIL ❌");

            form.Close();
        }
        catch (Exception ex)
        {
            log.AppendLine("테스트 중 예외: " + ex);
            pass = false;
        }

        string text = log.ToString();
        if (!string.IsNullOrEmpty(reportPath))
        {
            try { System.IO.File.WriteAllText(reportPath, text); } catch { }
        }

        return pass ? 0 : 1;
    }

    private static void ChangeDpi(Form form, int newDpi)
    {
        int oldDpi = form.DeviceDpi;
        double f = (double)newDpi / oldDpi;

        Rectangle b = form.Bounds;
        RECT suggested = new()
        {
            Left = b.Left,
            Top = b.Top,
            Right = b.Left + (int)Math.Round(b.Width * f),
            Bottom = b.Top + (int)Math.Round(b.Height * f)
        };

        IntPtr wParam = (IntPtr)((newDpi << 16) | newDpi);

        // 전역 지침의 순서: 자식에 BEFOREPARENT → 폼에 DPICHANGED → 자식에 AFTERPARENT.
        foreach (IntPtr child in ChildHandles(form))
        {
            SendMessageW(child, WM_DPICHANGED_BEFOREPARENT, wParam, IntPtr.Zero);
        }

        // SendMessage는 동기 호출이라 WinForms의 WM_DPICHANGED 처리가 즉시 수행된다.
        SendMessageW(form.Handle, WM_DPICHANGED, wParam, ref suggested);

        foreach (IntPtr child in ChildHandles(form))
        {
            SendMessageW(child, WM_DPICHANGED_AFTERPARENT, wParam, IntPtr.Zero);
        }

        Application.DoEvents();
    }

    private static List<IntPtr> ChildHandles(Control root)
    {
        List<IntPtr> handles = new();
        void Walk(Control c)
        {
            foreach (Control child in c.Controls)
            {
                if (child.IsHandleCreated)
                {
                    handles.Add(child.Handle);
                }

                Walk(child);
            }
        }

        Walk(root);
        return handles;
    }

    private sealed class LayoutSnapshot
    {
        public int Dpi;
        public int ClientW;
        public int ClientH;
        public Dictionary<Control, Rectangle> Bounds = new();
        public Dictionary<Control, int> Fonts = new();
    }

    private static LayoutSnapshot Snapshot(Form form)
    {
        LayoutSnapshot s = new()
        {
            Dpi = form.DeviceDpi,
            ClientW = form.ClientSize.Width,
            ClientH = form.ClientSize.Height
        };

        void Walk(Control c)
        {
            foreach (Control child in c.Controls)
            {
                s.Bounds[child] = RelativeToForm(form, child);
                s.Fonts[child] = child.Font.Height;
                Walk(child);
            }
        }

        Walk(form);
        return s;
    }

    private static Rectangle RelativeToForm(Form form, Control c)
    {
        Point screen = c.Parent!.PointToScreen(c.Location);
        Point client = form.PointToClient(screen);
        return new Rectangle(client, c.Size);
    }

    private static string Label(Control c)
    {
        string text = (c.Text ?? string.Empty).Replace("\n", " ").Trim();
        if (text.Length > 18)
        {
            text = text[..18] + "…";
        }

        return text.Length > 0 ? $"{c.GetType().Name}('{text}')" : c.GetType().Name;
    }

    private static string Fmt(Rectangle r) => $"({r.X},{r.Y} {r.Width}x{r.Height})";
}
