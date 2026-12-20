using System.Drawing;
using Microsoft.Web.WebView2.Core;

namespace MyTube;

/// <summary>
/// Edge/Chrome의 확장 관리 페이지처럼 동작하는 뷰.
/// WebView2 프로필에 설치된 확장을 나열하고, 압축 해제된(unpacked) 폴더에서 설치하거나
/// 사용/사용 안 함 전환 및 제거를 할 수 있다.
/// (참고: Chrome 웹 스토어에서 직접 설치하는 플로우는 WebView2에서 지원되지 않는다.)
/// </summary>
internal sealed class ExtensionsForm : Form
{
    private readonly CoreWebView2 _coreWebView2;
    private readonly bool _dark;

    private readonly Label _noteLabel;
    private readonly ListView _listView;
    private readonly FlowLayoutPanel _buttonPanel;
    private readonly Button _installButton;
    private readonly Button _toggleButton;
    private readonly Button _removeButton;
    private readonly Button _refreshButton;

    public ExtensionsForm(CoreWebView2 coreWebView2, bool dark)
    {
        _coreWebView2 = coreWebView2;
        _dark = dark;

        Text = "확장 관리";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(680, 440);
        MinimumSize = new Size(520, 340);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;

        _noteLabel = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 52,
            Padding = new Padding(12, 10, 12, 6),
            Text = "Chrome 웹 스토어에서 직접 설치는 WebView2에서 지원되지 않습니다.\n" +
                   "압축 해제된(unpacked) 확장 폴더(manifest.json 포함)를 선택해 설치하세요."
        };

        _listView = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            BorderStyle = BorderStyle.None
        };
        _listView.Columns.Add("이름", 220);
        _listView.Columns.Add("ID", 280);
        _listView.Columns.Add("상태", 100);

        _installButton = MakeButton("압축 해제된 확장 설치...");
        _toggleButton = MakeButton("사용/사용 안 함");
        _removeButton = MakeButton("제거");
        _refreshButton = MakeButton("새로고침");

        _installButton.Click += InstallButton_Click;
        _toggleButton.Click += ToggleButton_Click;
        _removeButton.Click += RemoveButton_Click;
        _refreshButton.Click += async (_, _) => await RefreshAsync();

        _buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.LeftToRight,
            Height = 52,
            Padding = new Padding(10, 8, 10, 8),
            WrapContents = false,
            AutoSize = false
        };
        _buttonPanel.Controls.AddRange(new Control[]
        {
            _installButton, _toggleButton, _removeButton, _refreshButton
        });

        // Dock=Fill 컨트롤을 먼저 추가해야 Top/Bottom이 공간을 차지하고 나머지를 채운다.
        Controls.Add(_listView);
        Controls.Add(_buttonPanel);
        Controls.Add(_noteLabel);

        ApplyTheme(_dark);
        Load += async (_, _) => await RefreshAsync();
    }

    private static Button MakeButton(string text) => new()
    {
        Text = text,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Margin = new Padding(4, 2, 4, 2),
        Padding = new Padding(8, 4, 8, 4)
    };

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // 다이얼로그 타이틀 바도 테마에 맞춰 적용.
        WindowTheme.Apply(Handle, _dark);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // 닫기 버튼이 없어 CancelButton을 쓸 수 없으므로 ESC를 직접 처리한다.
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private CoreWebView2BrowserExtension? SelectedExtension =>
        _listView.SelectedItems.Count > 0
            ? _listView.SelectedItems[0].Tag as CoreWebView2BrowserExtension
            : null;

    private async Task RefreshAsync()
    {
        try
        {
            IReadOnlyList<CoreWebView2BrowserExtension> extensions =
                await _coreWebView2.Profile.GetBrowserExtensionsAsync();

            _listView.BeginUpdate();
            _listView.Items.Clear();
            foreach (CoreWebView2BrowserExtension ext in extensions)
            {
                ListViewItem item = new(ext.Name);
                item.SubItems.Add(ext.Id);
                item.SubItems.Add(ext.IsEnabled ? "사용" : "사용 안 함");
                item.Tag = ext;
                if (_dark)
                {
                    item.ForeColor = DarkPalette.Text;
                }

                _listView.Items.Add(item);
            }

            _listView.EndUpdate();
        }
        catch (Exception ex)
        {
            ShowError("확장 목록을 불러오지 못했습니다.", ex);
        }
    }

    private async void InstallButton_Click(object? sender, EventArgs e)
    {
        using ImportExtensionsForm import = new(_coreWebView2, _dark);
        if (import.ShowDialog(this) == DialogResult.OK)
        {
            await RefreshAsync();
        }
    }

    private async void ToggleButton_Click(object? sender, EventArgs e)
    {
        CoreWebView2BrowserExtension? ext = SelectedExtension;
        if (ext is null)
        {
            return;
        }

        try
        {
            bool enable = !ext.IsEnabled;
            await ext.EnableAsync(enable);
            ExtensionStore.SetEnabled(ext.Id, enable);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            ShowError("상태 변경에 실패했습니다.", ex);
        }
    }

    private async void RemoveButton_Click(object? sender, EventArgs e)
    {
        CoreWebView2BrowserExtension? ext = SelectedExtension;
        if (ext is null)
        {
            return;
        }

        if (MessageBox.Show(
                this,
                $"'{ext.Name}' 확장을 제거할까요?",
                "확장 제거",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            await ExtensionStore.RemoveAsync(ext);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            ShowError("확장 제거에 실패했습니다.", ex);
        }
    }

    private void ShowError(string message, Exception ex) =>
        MessageBox.Show(
            this,
            message + "\n\n" + ex.Message,
            "오류",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);

    private void ApplyTheme(bool dark)
    {
        Color back = dark ? DarkPalette.Background : SystemColors.Control;
        Color fore = dark ? DarkPalette.Text : SystemColors.ControlText;

        BackColor = back;
        ForeColor = fore;
        _noteLabel.ForeColor = fore;
        _buttonPanel.BackColor = back;

        _listView.BackColor = dark ? DarkPalette.Surface : SystemColors.Window;
        _listView.ForeColor = dark ? DarkPalette.Text : SystemColors.WindowText;

        foreach (Button button in new[] { _installButton, _toggleButton, _removeButton, _refreshButton })
        {
            if (dark)
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = DarkPalette.Surface;
                button.ForeColor = DarkPalette.Text;
                button.FlatAppearance.BorderColor = DarkPalette.Border;
            }
            else
            {
                button.FlatStyle = FlatStyle.Standard;
                button.UseVisualStyleBackColor = true;
                button.ForeColor = SystemColors.ControlText;
            }
        }
    }
}
