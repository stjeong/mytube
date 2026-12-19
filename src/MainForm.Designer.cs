namespace MyTube;

partial class MainForm
{
    private System.ComponentModel.IContainer components = null;

    private MenuStrip menuStrip;
    private ToolStripMenuItem fileMenuItem;
    private ToolStripMenuItem newTabMenuItem;
    private ToolStripMenuItem newWindowMenuItem;
    private ToolStripSeparator fileSeparator;
    private ToolStripMenuItem exitMenuItem;
    private ToolStripMenuItem viewMenuItem;
    private ToolStripMenuItem themeMenuItem;
    private ToolStripMenuItem themeLightItem;
    private ToolStripMenuItem themeDarkItem;
    private ToolStripMenuItem themeDefaultItem;
    private ToolStripMenuItem playbackMenuItem;
    private ToolStripMenuItem playbackYoutubeItem;
    private ToolStripMenuItem playbackSingleItem;
    private ToolStripMenuItem playbackLoopItem;
    private ToolStripMenuItem toolsMenuItem;
    private ToolStripMenuItem settingsMenuItem;
    private ToolStripSeparator toolsSeparator;
    private ToolStripMenuItem extensionMenuItem;
    private ToolStripMenuItem helpMenuItem;
    private ToolStripMenuItem updateMenuItem;
    private ToolStripSeparator helpSeparator;
    private ToolStripMenuItem aboutMenuItem;
    private ToolStrip toolStrip;
    private ToolStripTextBox addressTextBox;
    private ToolStripButton goButton;
    private FlowLayoutPanel tabStrip;
    private Panel contentPanel;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }
        base.Dispose(disposing);
    }

    #region Windows Form Designer generated code

    private void InitializeComponent()
    {
        menuStrip = new MenuStrip();
        fileMenuItem = new ToolStripMenuItem();
        newTabMenuItem = new ToolStripMenuItem();
        newWindowMenuItem = new ToolStripMenuItem();
        fileSeparator = new ToolStripSeparator();
        exitMenuItem = new ToolStripMenuItem();
        viewMenuItem = new ToolStripMenuItem();
        themeMenuItem = new ToolStripMenuItem();
        themeLightItem = new ToolStripMenuItem();
        themeDarkItem = new ToolStripMenuItem();
        themeDefaultItem = new ToolStripMenuItem();
        playbackMenuItem = new ToolStripMenuItem();
        playbackYoutubeItem = new ToolStripMenuItem();
        playbackSingleItem = new ToolStripMenuItem();
        playbackLoopItem = new ToolStripMenuItem();
        toolsMenuItem = new ToolStripMenuItem();
        settingsMenuItem = new ToolStripMenuItem();
        toolsSeparator = new ToolStripSeparator();
        extensionMenuItem = new ToolStripMenuItem();
        helpMenuItem = new ToolStripMenuItem();
        updateMenuItem = new ToolStripMenuItem();
        helpSeparator = new ToolStripSeparator();
        aboutMenuItem = new ToolStripMenuItem();
        toolStrip = new ToolStrip();
        addressTextBox = new ToolStripTextBox();
        goButton = new ToolStripButton();
        tabStrip = new FlowLayoutPanel();
        contentPanel = new Panel();
        menuStrip.SuspendLayout();
        toolStrip.SuspendLayout();
        SuspendLayout();
        //
        // menuStrip
        //
        menuStrip.Items.AddRange(new ToolStripItem[] { fileMenuItem, viewMenuItem, toolsMenuItem, helpMenuItem });
        menuStrip.Location = new System.Drawing.Point(0, 0);
        menuStrip.Name = "menuStrip";
        menuStrip.TabIndex = 0;
        menuStrip.Text = "menuStrip";
        //
        // fileMenuItem (파일)
        //
        fileMenuItem.DropDownItems.AddRange(new ToolStripItem[] { newTabMenuItem, newWindowMenuItem, fileSeparator, exitMenuItem });
        fileMenuItem.Name = "fileMenuItem";
        fileMenuItem.Text = "파일(&F)";
        //
        // newTabMenuItem (새 탭) — 단축키 자체는 ProcessCmdKey/주입 스크립트가 처리하므로 표시만 한다.
        //
        newTabMenuItem.Name = "newTabMenuItem";
        newTabMenuItem.Text = "새 탭(&T)";
        newTabMenuItem.ShortcutKeyDisplayString = "Ctrl+T";
        newTabMenuItem.Click += NewTabMenuItem_Click;
        //
        // newWindowMenuItem (새 윈도우)
        //
        newWindowMenuItem.Name = "newWindowMenuItem";
        newWindowMenuItem.Text = "새 윈도우(&N)";
        newWindowMenuItem.ShortcutKeyDisplayString = "Ctrl+N";
        newWindowMenuItem.Click += NewWindowMenuItem_Click;
        //
        // fileSeparator
        //
        fileSeparator.Name = "fileSeparator";
        //
        // exitMenuItem (종료)
        //
        exitMenuItem.Name = "exitMenuItem";
        exitMenuItem.Text = "종료(&X)";
        exitMenuItem.Click += ExitMenuItem_Click;
        //
        // viewMenuItem (보기)
        //
        viewMenuItem.DropDownItems.AddRange(new ToolStripItem[] { themeMenuItem, playbackMenuItem });
        viewMenuItem.Name = "viewMenuItem";
        viewMenuItem.Text = "보기(&V)";
        //
        // themeMenuItem (테마)
        //
        themeMenuItem.DropDownItems.AddRange(new ToolStripItem[] { themeLightItem, themeDarkItem, themeDefaultItem });
        themeMenuItem.Name = "themeMenuItem";
        themeMenuItem.Text = "테마(&D)";
        //
        // themeLightItem (Light) - 라디오
        //
        themeLightItem.Name = "themeLightItem";
        themeLightItem.Text = "Light";
        themeLightItem.Tag = "radio";
        themeLightItem.Click += ThemeModeItem_Click;
        //
        // themeDarkItem (Dark) - 라디오
        //
        themeDarkItem.Name = "themeDarkItem";
        themeDarkItem.Text = "Dark";
        themeDarkItem.Tag = "radio";
        themeDarkItem.Click += ThemeModeItem_Click;
        //
        // themeDefaultItem (기본) - 라디오
        //
        themeDefaultItem.Name = "themeDefaultItem";
        themeDefaultItem.Text = "기본";
        themeDefaultItem.Tag = "radio";
        themeDefaultItem.Click += ThemeModeItem_Click;
        //
        // playbackMenuItem (재생)
        //
        playbackMenuItem.DropDownItems.AddRange(new ToolStripItem[] { playbackYoutubeItem, playbackSingleItem, playbackLoopItem });
        playbackMenuItem.Name = "playbackMenuItem";
        playbackMenuItem.Text = "재생(&P)";
        //
        // playbackYoutubeItem (유튜브 방식) - 라디오
        //
        playbackYoutubeItem.Name = "playbackYoutubeItem";
        playbackYoutubeItem.Text = "유튜브 방식";
        playbackYoutubeItem.Tag = "radio";
        playbackYoutubeItem.Click += PlaybackModeItem_Click;
        //
        // playbackSingleItem (단일 재생) - 라디오
        //
        playbackSingleItem.Name = "playbackSingleItem";
        playbackSingleItem.Text = "단일 재생";
        playbackSingleItem.Tag = "radio";
        playbackSingleItem.Click += PlaybackModeItem_Click;
        //
        // playbackLoopItem (단일 연속 재생) - 라디오
        //
        playbackLoopItem.Name = "playbackLoopItem";
        playbackLoopItem.Text = "단일 연속 재생";
        playbackLoopItem.Tag = "radio";
        playbackLoopItem.Click += PlaybackModeItem_Click;
        //
        // toolsMenuItem (도구)
        //
        toolsMenuItem.DropDownItems.AddRange(new ToolStripItem[] { settingsMenuItem, toolsSeparator, extensionMenuItem });
        toolsMenuItem.Name = "toolsMenuItem";
        toolsMenuItem.Text = "도구(&T)";
        //
        // settingsMenuItem (설정)
        //
        settingsMenuItem.Name = "settingsMenuItem";
        settingsMenuItem.Text = "설정(&S)...";
        settingsMenuItem.Click += SettingsMenuItem_Click;
        //
        // extensionMenuItem (확장)
        //
        extensionMenuItem.Name = "extensionMenuItem";
        extensionMenuItem.Text = "확장(&E)...";
        extensionMenuItem.Click += ExtensionMenuItem_Click;
        //
        // helpMenuItem (도움말)
        //
        helpMenuItem.DropDownItems.AddRange(new ToolStripItem[] { updateMenuItem, helpSeparator, aboutMenuItem });
        helpMenuItem.Name = "helpMenuItem";
        helpMenuItem.Text = "도움말(&H)";
        //
        // updateMenuItem (최신 버전 업데이트)
        //
        updateMenuItem.Name = "updateMenuItem";
        updateMenuItem.Text = "최신 버전 업데이트(&U)...";
        updateMenuItem.Click += UpdateMenuItem_Click;
        //
        // aboutMenuItem (정보)
        //
        aboutMenuItem.Name = "aboutMenuItem";
        aboutMenuItem.Text = "정보(&A)...";
        aboutMenuItem.Click += AboutMenuItem_Click;
        //
        // toolStrip (주소줄 툴바)
        //
        toolStrip.GripStyle = ToolStripGripStyle.Hidden;
        toolStrip.Items.AddRange(new ToolStripItem[] { addressTextBox, goButton });
        toolStrip.Location = new System.Drawing.Point(0, 58);
        toolStrip.Name = "toolStrip";
        toolStrip.TabIndex = 2;
        toolStrip.SizeChanged += ToolStrip_SizeChanged;
        //
        // addressTextBox (주소 입력란)
        //
        addressTextBox.Name = "addressTextBox";
        addressTextBox.AutoSize = false;
        addressTextBox.Width = 400;
        addressTextBox.KeyDown += AddressTextBox_KeyDown;
        //
        // goButton (이동 버튼)
        //
        goButton.Name = "goButton";
        goButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        goButton.Text = "Go";
        goButton.ToolTipText = "입력한 주소로 이동";
        goButton.Click += GoButton_Click;
        //
        // tabStrip (탭 머리글)
        //
        tabStrip.Dock = DockStyle.Top;
        tabStrip.Height = 34;
        tabStrip.WrapContents = false;
        tabStrip.AutoScroll = true;
        tabStrip.Padding = new Padding(6, 4, 6, 0);
        tabStrip.Name = "tabStrip";
        tabStrip.TabIndex = 1;
        //
        // contentPanel (활성 탭 표시 영역)
        //
        contentPanel.Dock = DockStyle.Fill;
        contentPanel.Name = "contentPanel";
        contentPanel.TabIndex = 3;
        //
        // MainForm
        //
        AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new System.Drawing.Size(1280, 800);
        Controls.Add(contentPanel);
        Controls.Add(toolStrip);
        Controls.Add(tabStrip);
        Controls.Add(menuStrip);
        MainMenuStrip = menuStrip;
        MinimumSize = new System.Drawing.Size(560, 400);
        Name = "MainForm";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "MyTube";
        Load += MainForm_Load;
        menuStrip.ResumeLayout(false);
        menuStrip.PerformLayout();
        toolStrip.ResumeLayout(false);
        toolStrip.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    #endregion
}
