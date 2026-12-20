using System.Drawing;
using System.IO;

namespace MyTube;

/// <summary>
/// 환경 설정 창. 녹화 저장 디렉터리와 MP4 자동 변환 여부를 지정한다.
/// 확인 시 전달받은 AppSettings를 수정하고 저장한다.
/// </summary>
internal sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly bool _dark;

    private readonly Label _saveDirLabel;
    private readonly TextBox _saveDirBox;
    private readonly Button _browseDirButton;
    private readonly CheckBox _convertCheck;
    private readonly CheckBox _runAtStartupCheck;
    private readonly Button _claudeButton;
    private readonly Button _okButton;
    private readonly Button _cancelButton;
    private readonly TableLayoutPanel _table;
    private readonly FlowLayoutPanel _buttonPanel;

    public SettingsForm(AppSettings settings, bool dark)
    {
        _settings = settings;
        _dark = dark;

        Text = "설정";
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 220);

        _saveDirLabel = new Label
        {
            Text = "녹화 저장 디렉터리",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 9, 8, 3)
        };
        _saveDirBox = new TextBox
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Text = settings.SaveDirectory ?? string.Empty
        };
        _browseDirButton = new Button { Text = "찾아보기...", AutoSize = true, Anchor = AnchorStyles.Left };
        _browseDirButton.Click += BrowseDir_Click;

        _convertCheck = new CheckBox
        {
            Text = "녹화 후 MP4로 자동 변환",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 10, 3, 6),
            Checked = settings.ConvertToMp4
        };

        _runAtStartupCheck = new CheckBox
        {
            Text = "Run at startup (Windows 시작 시 자동 실행)",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 4, 3, 6),
            Checked = StartupRegistration.IsEnabled()
        };

        // Claude 연동: API 키 입력 창을 연다(키는 확인/취소와 무관하게 그 창에서 바로 저장).
        _claudeButton = new Button
        {
            Text = "Claude 연동...",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 6, 3, 3)
        };
        _claudeButton.Click += (_, _) =>
        {
            using ClaudeKeyForm form = new(_dark);
            form.ShowDialog(this);
        };

        _table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 4,
            Padding = new Padding(14, 14, 14, 6)
        };
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < 4; i++)
        {
            _table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        _table.Controls.Add(_saveDirLabel, 0, 0);
        _table.Controls.Add(_saveDirBox, 1, 0);
        _table.Controls.Add(_browseDirButton, 2, 0);

        _table.Controls.Add(_convertCheck, 0, 1);
        _table.SetColumnSpan(_convertCheck, 3);

        _table.Controls.Add(_runAtStartupCheck, 0, 2);
        _table.SetColumnSpan(_runAtStartupCheck, 3);

        _table.Controls.Add(_claudeButton, 0, 3);
        _table.SetColumnSpan(_claudeButton, 3);

        _okButton = new Button { Text = "확인", AutoSize = true, DialogResult = DialogResult.OK, Margin = new Padding(6, 3, 3, 3) };
        _cancelButton = new Button { Text = "취소", AutoSize = true, DialogResult = DialogResult.Cancel, Margin = new Padding(6, 3, 3, 3) };
        _okButton.Click += OkButton_Click;

        _buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 48,
            Padding = new Padding(14, 8, 14, 8)
        };
        _buttonPanel.Controls.Add(_cancelButton);
        _buttonPanel.Controls.Add(_okButton);

        Controls.Add(_table);
        Controls.Add(_buttonPanel);

        AcceptButton = _okButton;
        CancelButton = _cancelButton;

        ApplyTheme(_dark);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowTheme.Apply(Handle, _dark);
    }

    private void BrowseDir_Click(object? sender, EventArgs e)
    {
        using FolderBrowserDialog dialog = new()
        {
            Description = "녹화 파일을 저장할 기본 디렉터리 선택",
            UseDescriptionForTitle = true
        };

        if (!string.IsNullOrWhiteSpace(_saveDirBox.Text) && Directory.Exists(_saveDirBox.Text))
        {
            dialog.SelectedPath = _saveDirBox.Text;
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _saveDirBox.Text = dialog.SelectedPath;
        }
    }

    private void OkButton_Click(object? sender, EventArgs e)
    {
        string dir = _saveDirBox.Text.Trim();
        if (dir.Length > 0 && !Directory.Exists(dir))
        {
            DialogResult answer = MessageBox.Show(
                this,
                "지정한 저장 디렉터리가 존재하지 않습니다. 새로 만들까요?",
                "설정",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (answer == DialogResult.Cancel)
            {
                DialogResult = DialogResult.None; // 창 유지
                return;
            }

            if (answer == DialogResult.Yes)
            {
                try
                {
                    Directory.CreateDirectory(dir);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "디렉터리를 만들지 못했습니다.\n" + ex.Message,
                        "설정", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    DialogResult = DialogResult.None;
                    return;
                }
            }
        }

        _settings.SaveDirectory = dir.Length == 0 ? null : dir;
        _settings.ConvertToMp4 = _convertCheck.Checked;
        _settings.Save();

        // 자동 실행: 레지스트리(HKCU\...\Run)에 등록/해제.
        if (!StartupRegistration.SetEnabled(_runAtStartupCheck.Checked))
        {
            MessageBox.Show(this,
                "자동 실행 설정을 레지스트리에 기록하지 못했습니다.",
                "설정", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ApplyTheme(bool dark)
    {
        Color back = dark ? DarkPalette.Background : SystemColors.Control;
        Color fore = dark ? DarkPalette.Text : SystemColors.ControlText;

        BackColor = back;
        ForeColor = fore;
        _table.BackColor = back;
        _buttonPanel.BackColor = back;

        _saveDirLabel.ForeColor = fore;

        // 다크에서는 기본 체크박스 네모의 테두리 대비가 낮아, Flat 스타일로 또렷하게 그린다.
        foreach (CheckBox cb in new[] { _convertCheck, _runAtStartupCheck })
        {
            cb.ForeColor = fore;
            cb.BackColor = back;
            if (dark)
            {
                cb.FlatStyle = FlatStyle.Flat;
                cb.FlatAppearance.BorderColor = Color.FromArgb(120, 120, 120);
                cb.FlatAppearance.CheckedBackColor = DarkPalette.Surface;
            }
            else
            {
                cb.FlatStyle = FlatStyle.Standard;
                cb.UseVisualStyleBackColor = true;
            }
        }

        _saveDirBox.BackColor = dark ? DarkPalette.Surface : SystemColors.Window;
        _saveDirBox.ForeColor = dark ? DarkPalette.Text : SystemColors.WindowText;
        _saveDirBox.BorderStyle = BorderStyle.FixedSingle;

        foreach (Button button in new[] { _browseDirButton, _claudeButton, _okButton, _cancelButton })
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
