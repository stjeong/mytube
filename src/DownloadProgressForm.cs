using System.Drawing;
using System.IO;
using System.Net.Http;

namespace MyTube;

/// <summary>
/// 파일 다운로드 진행률을 보여주는 모달 창. <see cref="RunAsync"/> 하나로 표시·다운로드·종료를 처리한다.
/// </summary>
internal sealed class DownloadProgressForm : Form
{
    private readonly bool _dark;
    private readonly Label _label;
    private readonly ProgressBar _bar;
    private string _prefix = string.Empty;

    private DownloadProgressForm(string title, bool dark)
    {
        _dark = dark;

        Text = "다운로드";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(440, 104);

        _label = new Label
        {
            Text = title,
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 44,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(16, 10, 16, 0)
        };
        _bar = new ProgressBar
        {
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 30,
            Dock = DockStyle.Top,
            Height = 22,
            Margin = new Padding(16, 0, 16, 0)
        };

        Panel barHost = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(16, 4, 16, 0) };
        barHost.Controls.Add(_bar);

        Controls.Add(barHost);
        Controls.Add(_label);

        ApplyTheme(dark);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowTheme.Apply(Handle, _dark);
    }

    /// <summary>창을 띄워 다운로드하고, 성공 여부를 반환한다.</summary>
    public static async Task<bool> RunAsync(IWin32Window owner, string url, string destPath, string title, bool dark)
    {
        using DownloadProgressForm form = new(title, dark);
        bool result = false;

        form.Shown += async (_, _) =>
        {
            result = await form.DownloadAsync(url, destPath);
            form.DialogResult = result ? DialogResult.OK : DialogResult.Cancel;
        };

        form.ShowDialog(owner);
        return result;
    }

    /// <summary>여러 파일을 순차 다운로드한다. 하나라도 실패하면 중단하고 false를 반환한다.</summary>
    public static bool RunMulti(IReadOnlyList<(string Url, string Dest, string Label)> items, string title, bool dark)
    {
        using DownloadProgressForm form = new(title, dark);
        bool allOk = false;

        form.Shown += async (_, _) =>
        {
            allOk = true;
            for (int i = 0; i < items.Count; i++)
            {
                form._prefix = $"[{i + 1}/{items.Count}] {items[i].Label}  ";
                bool ok = await form.DownloadAsync(items[i].Url, items[i].Dest);
                if (!ok)
                {
                    allOk = false;
                    break;
                }
            }

            form.DialogResult = allOk ? DialogResult.OK : DialogResult.Cancel;
        };

        form.ShowDialog();
        return allOk;
    }

    private async Task<bool> DownloadAsync(string url, string destPath)
    {
        try
        {
            using HttpClient http = new() { Timeout = Timeout.InfiniteTimeSpan };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("MyTube-Updater");

            using HttpResponseMessage resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();

            long? total = resp.Content.Headers.ContentLength;
            _bar.Style = total is > 0 ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;

            await using Stream src = await resp.Content.ReadAsStreamAsync();
            await using FileStream dst = File.Create(destPath);

            byte[] buffer = new byte[81920];
            long read = 0;
            int n;
            while ((n = await src.ReadAsync(buffer)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n));
                read += n;
                Report(read, total);
            }

            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "다운로드에 실패했습니다.\n\n" + ex.Message,
                "업데이트", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void Report(long read, long? total)
    {
        // WinForms 동기화 컨텍스트로 이어지므로 UI 갱신은 직접 호출해도 안전.
        double mb = read / 1024d / 1024d;
        if (total is > 0)
        {
            double totalMb = total.Value / 1024d / 1024d;
            int pct = (int)Math.Min(100, read * 100 / total.Value);
            _bar.Value = pct;
            _label.Text = $"{_prefix}다운로드 중...  {mb:0.0} / {totalMb:0.0} MB  ({pct}%)";
        }
        else
        {
            _label.Text = $"{_prefix}다운로드 중...  {mb:0.0} MB";
        }
    }

    private void ApplyTheme(bool dark)
    {
        Color back = dark ? DarkPalette.Background : SystemColors.Control;
        Color fore = dark ? DarkPalette.Text : SystemColors.ControlText;
        BackColor = back;
        ForeColor = fore;
        _label.ForeColor = fore;
        _label.BackColor = back;
    }
}
