using System.Drawing;

namespace MyTube;

/// <summary>
/// "정보" 창. 앱 이름/버전/설명을 보여준다. 다크 테마를 지원하기 위해
/// MessageBox 대신 커스텀 폼으로 구성한다(SettingsForm과 동일한 테마 적용 방식).
/// </summary>
internal sealed class AboutForm : Form
{
    private readonly bool _dark;

    private readonly PictureBox _icon;
    private readonly Label _nameLabel;
    private readonly Label _versionLabel;
    private readonly Label _descLabel;
    private readonly Button _okButton;
    private readonly TableLayoutPanel _table;
    private readonly FlowLayoutPanel _buttonPanel;

    public AboutForm(string version, bool dark)
    {
        _dark = dark;

        Text = "정보";
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(420, 190);

        _icon = new PictureBox
        {
            Image = AppIcon.Shared?.ToBitmap(),
            SizeMode = PictureBoxSizeMode.Zoom,
            Width = 48,
            Height = 48,
            Anchor = AnchorStyles.Top,
            Margin = new Padding(3, 3, 14, 3)
        };

        _nameLabel = new Label
        {
            Text = "MyTube",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Font = new Font(Font.FontFamily, 14f, FontStyle.Bold),
            Margin = new Padding(3, 2, 3, 2)
        };
        _versionLabel = new Label
        {
            Text = $"버전 {version}",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 2, 3, 8)
        };
        _descLabel = new Label
        {
            Text = "WebView2로 YouTube를 호스팅하는 데스크톱 앱입니다.",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 2, 3, 2)
        };

        _table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            Padding = new Padding(18, 18, 18, 6)
        };
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++)
        {
            _table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        _table.Controls.Add(_icon, 0, 0);
        _table.SetRowSpan(_icon, 3);
        _table.Controls.Add(_nameLabel, 1, 0);
        _table.Controls.Add(_versionLabel, 1, 1);
        _table.Controls.Add(_descLabel, 1, 2);

        _okButton = new Button
        {
            Text = "확인",
            AutoSize = true,
            DialogResult = DialogResult.OK,
            Margin = new Padding(6, 3, 3, 3)
        };

        _buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 48,
            Padding = new Padding(14, 8, 14, 8)
        };
        _buttonPanel.Controls.Add(_okButton);

        Controls.Add(_table);
        Controls.Add(_buttonPanel);

        AcceptButton = _okButton;
        CancelButton = _okButton;

        ApplyTheme(_dark);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowTheme.Apply(Handle, _dark);
    }

    private void ApplyTheme(bool dark)
    {
        Color back = dark ? DarkPalette.Background : SystemColors.Control;
        Color fore = dark ? DarkPalette.Text : SystemColors.ControlText;

        BackColor = back;
        ForeColor = fore;
        _table.BackColor = back;
        _buttonPanel.BackColor = back;

        _nameLabel.ForeColor = fore;
        _versionLabel.ForeColor = fore;
        _descLabel.ForeColor = fore;

        if (dark)
        {
            _okButton.FlatStyle = FlatStyle.Flat;
            _okButton.BackColor = DarkPalette.Surface;
            _okButton.ForeColor = DarkPalette.Text;
            _okButton.FlatAppearance.BorderColor = DarkPalette.Border;
        }
        else
        {
            _okButton.FlatStyle = FlatStyle.Standard;
            _okButton.UseVisualStyleBackColor = true;
            _okButton.ForeColor = SystemColors.ControlText;
        }
    }
}
