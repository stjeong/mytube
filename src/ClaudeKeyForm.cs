using System.Drawing;

namespace MyTube;

/// <summary>
/// "Claude 연동" 창. Claude API 키를 입력받아 <see cref="ClaudeConfig"/>에 암호화해 저장한다.
/// </summary>
internal sealed class ClaudeKeyForm : Form
{
    private readonly bool _dark;

    private readonly Label _infoLabel;
    private readonly Label _keyLabel;
    private readonly TextBox _keyBox;
    private readonly CheckBox _showCheck;
    private readonly LinkLabel _consoleLink;
    private readonly Button _saveButton;
    private readonly Button _deleteButton;
    private readonly Button _cancelButton;
    private readonly TableLayoutPanel _table;
    private readonly FlowLayoutPanel _buttonPanel;

    public ClaudeKeyForm(bool dark)
    {
        _dark = dark;

        Text = "Claude 연동";
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(520, 200);

        bool hasKey = ClaudeConfig.HasApiKey;

        _infoLabel = new Label
        {
            AutoSize = true,
            Margin = new Padding(3, 3, 3, 10),
            Text = hasKey
                ? "API 키가 저장되어 있습니다. 바꾸려면 새 키를 입력하세요."
                : "선택한 텍스트를 번역하는 데 사용할 Claude API 키를 입력하세요."
        };

        _keyLabel = new Label
        {
            Text = "API 키",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 7, 8, 3)
        };
        _keyBox = new TextBox
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            UseSystemPasswordChar = true,
            PlaceholderText = hasKey ? "(저장됨)" : "sk-ant-..."
        };
        _showCheck = new CheckBox { Text = "표시", AutoSize = true, Anchor = AnchorStyles.Left };
        _showCheck.CheckedChanged += (_, _) => _keyBox.UseSystemPasswordChar = !_showCheck.Checked;

        _consoleLink = new LinkLabel
        {
            Text = "API 키 발급: Claude Console (platform.claude.com)",
            AutoSize = true,
            Margin = new Padding(3, 8, 3, 3)
        };
        _consoleLink.LinkClicked += (_, _) => OpenUrl("https://platform.claude.com/settings/keys");

        _table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 3,
            Padding = new Padding(14, 14, 14, 6)
        };
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < 3; i++)
        {
            _table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        _table.Controls.Add(_infoLabel, 0, 0);
        _table.SetColumnSpan(_infoLabel, 3);
        _table.Controls.Add(_keyLabel, 0, 1);
        _table.Controls.Add(_keyBox, 1, 1);
        _table.Controls.Add(_showCheck, 2, 1);
        _table.Controls.Add(_consoleLink, 0, 2);
        _table.SetColumnSpan(_consoleLink, 3);

        _saveButton = new Button { Text = "저장", AutoSize = true, Margin = new Padding(6, 3, 3, 3) };
        _deleteButton = new Button { Text = "키 삭제", AutoSize = true, Margin = new Padding(6, 3, 3, 3), Enabled = hasKey };
        _cancelButton = new Button { Text = "취소", AutoSize = true, DialogResult = DialogResult.Cancel, Margin = new Padding(6, 3, 3, 3) };
        _saveButton.Click += SaveButton_Click;
        _deleteButton.Click += DeleteButton_Click;

        _buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 48,
            Padding = new Padding(14, 8, 14, 8)
        };
        _buttonPanel.Controls.Add(_cancelButton);
        _buttonPanel.Controls.Add(_saveButton);
        _buttonPanel.Controls.Add(_deleteButton);

        Controls.Add(_table);
        Controls.Add(_buttonPanel);

        AcceptButton = _saveButton;
        CancelButton = _cancelButton;

        ApplyTheme(_dark);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowTheme.Apply(Handle, _dark);
    }

    private void SaveButton_Click(object? sender, EventArgs e)
    {
        string key = _keyBox.Text.Trim();
        if (key.Length == 0)
        {
            if (ClaudeConfig.HasApiKey)
            {
                DialogResult = DialogResult.Cancel; // 새 키 없이 저장 = 기존 키 유지
                Close();
                return;
            }

            MessageBox.Show(this, "API 키를 입력하세요.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            ClaudeConfig.SaveApiKey(key);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "API 키를 저장하지 못했습니다.\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    private void DeleteButton_Click(object? sender, EventArgs e)
    {
        if (MessageBox.Show(this, "저장된 API 키를 삭제할까요?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            ClaudeConfig.SaveApiKey(null);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "API 키를 삭제하지 못했습니다.\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    private static void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // 브라우저 실행 실패 무시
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
        _infoLabel.ForeColor = fore;
        _keyLabel.ForeColor = fore;
        _consoleLink.LinkColor = dark ? Color.FromArgb(120, 170, 255) : SystemColors.HotTrack;

        _showCheck.ForeColor = fore;
        _showCheck.BackColor = back;
        if (dark)
        {
            _showCheck.FlatStyle = FlatStyle.Flat;
            _showCheck.FlatAppearance.BorderColor = Color.FromArgb(120, 120, 120);
            _showCheck.FlatAppearance.CheckedBackColor = DarkPalette.Surface;
        }

        _keyBox.BackColor = dark ? DarkPalette.Surface : SystemColors.Window;
        _keyBox.ForeColor = dark ? DarkPalette.Text : SystemColors.WindowText;
        _keyBox.BorderStyle = BorderStyle.FixedSingle;

        foreach (Button button in new[] { _saveButton, _deleteButton, _cancelButton })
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
