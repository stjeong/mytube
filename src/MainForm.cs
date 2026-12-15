using Microsoft.Web.WebView2.Core;

namespace MyTube;

public partial class MainForm : Form
{
    private const string YouTubeUrl = "https://www.youtube.com";

    private readonly AppSettings _settings = AppSettings.Load();
    private bool _isDark;

    // WebView2 환경은 모든 MyTube 창이 공유한다(같은 사용자 데이터 폴더/브라우저 프로세스).
    private static Task<CoreWebView2Environment>? s_environmentTask;

    private CoreWebView2Environment? _environment;
    private readonly List<TabEntry> _tabs = new();
    private TabEntry? _active;
    private Label newTabButton = null!;
    private readonly SplashForm? _splash;
    private readonly string _initialUrl;
    private readonly bool _restoreSession;

    private bool _isFullScreen;
    private FormBorderStyle _prevBorderStyle;
    private FormWindowState _prevWindowState;

    // 전체 화면에서 화면 상단 끝에 마우스가 닿으면 표시하는 닫기(X) 버튼.
    // WebView2가 마우스 메시지를 가져가므로 커서 위치를 짧은 주기로 확인한다.
    private readonly System.Windows.Forms.Timer _edgeTimer = new() { Interval = 100 };
    private FullScreenExitButton? _exitButton;
    private bool _cursorAtTopEdge;

    // 탭 머리글 우클릭 메뉴(모든 탭이 공유). _menuTab은 메뉴를 연 탭.
    private readonly ContextMenuStrip _tabMenu = new();
    private TabEntry? _menuTab;

    private sealed class TabEntry
    {
        public required BrowserTab Browser { get; init; }
        public required Panel Header { get; init; }
        public required Label Title { get; init; }
        public required Label Close { get; init; }
    }

    /// <param name="restoreSession">true면 지난 종료 때의 탭들을 복원한다(앱 시작 시 첫 창).</param>
    internal MainForm(SplashForm? splash = null, string? initialUrl = null, bool restoreSession = false)
    {
        _splash = splash;
        _initialUrl = string.IsNullOrEmpty(initialUrl) ? YouTubeUrl : initialUrl;
        _restoreSession = restoreSession;

        InitializeComponent();
        AppIcon.Apply(this);

        // 타이틀바에 버전 표시(예: "MyTube v1.0.41").
        string version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        Text = $"MyTube v{version}";

        // 준비될 때까지 메인 창은 숨긴다(스플래시만 보이도록). 핸들은 생성되므로 WebView2 초기화 가능.
        if (_splash is not null)
        {
            Opacity = 0;
        }

        // 창 표시 전에 테마를 미리 적용(라이트 플래시 방지). 이벤트를 잠시 떼고 복원.
        darkThemeMenuItem.CheckedChanged -= DarkThemeMenuItem_CheckedChanged;
        darkThemeMenuItem.Checked = _settings.DarkTheme;
        darkThemeMenuItem.CheckedChanged += DarkThemeMenuItem_CheckedChanged;
        _isDark = _settings.DarkTheme;

        // 저장된 재생 모드 복원(체크 표시만, 저장/탭 적용은 하지 않음).
        UpdatePlaybackChecks(_settings.PlaybackMode);

        CreateNewTabButton();
        CreateTabMenu();
        ApplyChromeTheme(_settings.DarkTheme);

        _edgeTimer.Tick += EdgeTimer_Tick;

        // 닫힐 때 이 창의 탭들과 현재 탭을 기억한다(마지막으로 닫힌 창 기준).
        // 마지막 탭을 닫아 창이 닫힌 경우엔 빈 목록이 저장되어 다음 실행은 홈으로 시작한다.
        FormClosing += (_, _) => SaveSession();
        FormClosed += (_, _) =>
        {
            _edgeTimer.Dispose();
            _exitButton?.Dispose();
            _tabMenu.Dispose();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowTheme.Apply(Handle, _isDark);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // WinForms 컨트롤 포커스 시의 단축키 → 활성 탭에 전달.
        // (WebView2 포커스 시엔 각 탭에 주입된 스크립트가 처리한다.)
        BrowserTab? tab = _active?.Browser;
        if (tab is not null)
        {
            switch (keyData)
            {
                case Keys.Control | Keys.R:
                    tab.ToggleRecord();
                    return true;
                case Keys.F5:
                    tab.Reload();
                    return true;
                case Keys.Control | Keys.F:
                    _ = tab.ShowFindBarAsync();
                    return true;
                case Keys.Alt | Keys.Left:
                    tab.GoBack();
                    return true;
                case Keys.Alt | Keys.Right:
                    tab.GoForward();
                    return true;
            }
        }

        if (keyData == (Keys.Control | Keys.T))
        {
            AddTab(YouTubeUrl);
            return true;
        }

        if (keyData == (Keys.Control | Keys.N))
        {
            OpenNewWindow(YouTubeUrl);
            return true;
        }

        if (keyData == (Keys.Control | Keys.PageUp))
        {
            ActivateRelativeTab(-1);
            return true;
        }

        if (keyData == (Keys.Control | Keys.PageDown))
        {
            ActivateRelativeTab(1);
            return true;
        }

        if ((keyData == (Keys.Control | Keys.W) || keyData == (Keys.Control | Keys.F4))
            && _active is not null)
        {
            CloseTab(_active);
            return true;
        }

        if (keyData == Keys.Escape && _isFullScreen)
        {
            ExitFullScreen();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ===== 전체 화면 (F11) =====

    private void ToggleFullScreen()
    {
        if (_isFullScreen)
        {
            ExitFullScreen();
        }
        else
        {
            EnterFullScreen();
        }
    }

    private void EnterFullScreen()
    {
        if (_isFullScreen)
        {
            return;
        }

        _isFullScreen = true;
        _prevBorderStyle = FormBorderStyle;
        _prevWindowState = WindowState;

        SuspendLayout();

        // 앱 크롬(메뉴/주소줄/탭)과 탭 내부 녹화 도구 모음을 숨긴다.
        menuStrip.Visible = false;
        toolStrip.Visible = false;
        tabStrip.Visible = false;
        foreach (TabEntry t in _tabs)
        {
            t.Browser.SetChromeVisible(false);
        }

        // 창 프레임을 숨기고 화면 전체를 덮는다(작업표시줄 포함).
        FormBorderStyle = FormBorderStyle.None;
        WindowState = FormWindowState.Normal; // 재적용을 위해 초기화
        WindowState = FormWindowState.Maximized;

        ResumeLayout();

        _cursorAtTopEdge = true; // 진입 직후 커서가 이미 상단에 있어도 바로 띄우지 않는다.
        _edgeTimer.Start();
    }

    private void ExitFullScreen()
    {
        if (!_isFullScreen)
        {
            return;
        }

        _isFullScreen = false;

        _edgeTimer.Stop();
        _exitButton?.HideButton();

        SuspendLayout();

        FormBorderStyle = _prevBorderStyle;
        WindowState = _prevWindowState;

        menuStrip.Visible = true;
        toolStrip.Visible = true;
        tabStrip.Visible = true;
        foreach (TabEntry t in _tabs)
        {
            t.Browser.SetChromeVisible(true);
        }

        ResumeLayout();
    }

    private void EdgeTimer_Tick(object? sender, EventArgs e)
    {
        // 메인 창이 전경일 때만(다른 앱 사용 중엔 띄우지 않음).
        if (!_isFullScreen || ActiveForm != this)
        {
            _cursorAtTopEdge = false;
            return;
        }

        Point p = Cursor.Position;
        Rectangle screen = Screen.FromControl(this).Bounds;
        bool atTop = p.Y <= screen.Top + 1 && p.X >= screen.Left && p.X < screen.Right;

        // 상단 끝에 '새로' 닿았을 때만 표시(머물러 있어도 5초 뒤엔 사라진다).
        if (atTop && !_cursorAtTopEdge)
        {
            if (_exitButton is null)
            {
                _exitButton = new FullScreenExitButton();
                _exitButton.ExitRequested += (_, _) => ExitFullScreenLikeF();
            }

            _exitButton.ShowOn(this);
        }

        _cursorAtTopEdge = atTop;
    }

    /// <summary>'f' 키로 전체 화면을 토글해 나간 것과 같은 효과: 앱과 플레이어 전체 화면을 모두 해제.</summary>
    private void ExitFullScreenLikeF()
    {
        ExitFullScreen();
        if (_active is not null)
        {
            _ = _active.Browser.ExitPlayerFullScreenAsync();
        }
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (_exitButton is { Visible: true })
        {
            _exitButton.ShowOn(this);
        }
    }

    private async void MainForm_Load(object? sender, EventArgs e)
    {
        AdjustAddressBoxWidth();

        try
        {
            _environment = await (s_environmentTask ??= CreateEnvironmentAsync());

            // 현재 탭의 WebView2가 준비될 때까지 기다린 뒤 스플래시를 닫는다.
            await OpenInitialTabsAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                "WebView2 초기화에 실패했습니다.\n\n" +
                "WebView2 런타임이 설치되어 있는지 확인해 주세요.\n\n" + ex.Message,
                "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            // 메인 창을 표시하고 스플래시를 닫는다(데스크톱이 잠깐 보이지 않도록 순서 유지).
            Opacity = 1;
            Activate();
            _splash?.Close();
            _splash?.Dispose();
        }
    }

    /// <summary>
    /// 첫 탭(들)을 연다. 세션 복원이면 지난번 탭들을 순서대로 열고 현재 탭을 다시 선택한다.
    /// 반환 작업은 현재 탭의 WebView2 초기화가 끝나면 완료된다.
    /// </summary>
    private Task OpenInitialTabsAsync()
    {
        SessionState? session = _restoreSession ? SessionState.Load() : null;
        if (session is null || session.Urls.Count == 0)
        {
            return AddTabInternal(_initialUrl).Init;
        }

        List<(TabEntry Entry, Task Init)> opened = new();
        foreach (string url in session.Urls)
        {
            opened.Add(AddTabInternal(url));
        }

        (TabEntry active, Task activeInit) = opened[Math.Clamp(session.ActiveIndex, 0, opened.Count - 1)];
        ActivateTab(active);
        return activeInit;
    }

    private void SaveSession()
    {
        SessionState state = new();
        int activeIndex = 0;
        foreach (TabEntry t in _tabs)
        {
            string url = t.Browser.CurrentUrl;
            if (!SessionState.IsRestorable(url))
            {
                continue;
            }

            if (ReferenceEquals(t, _active))
            {
                activeIndex = state.Urls.Count;
            }

            state.Urls.Add(url);
        }

        state.ActiveIndex = activeIndex;
        state.Save();
    }

    private static Task<CoreWebView2Environment> CreateEnvironmentAsync()
    {
        string userDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MyTube",
            "WebView2");
        Directory.CreateDirectory(userDataFolder);

        CoreWebView2EnvironmentOptions options = new() { AreBrowserExtensionsEnabled = true };
        return CoreWebView2Environment.CreateAsync(null, userDataFolder, options);
    }

    /// <summary>링크를 새 MyTube 창으로 연다("Open link in new window").</summary>
    private void OpenNewWindow(string url)
    {
        MainForm window = new(initialUrl: url);

        // 일반 창 상태면 현재 창과 같은 크기로 살짝 비켜서 띄운다.
        if (WindowState == FormWindowState.Normal && !_isFullScreen)
        {
            int offset = LogicalToDeviceUnits(30);
            window.StartPosition = FormStartPosition.Manual;
            window.Bounds = new Rectangle(Left + offset, Top + offset, Width, Height);
        }

        window.Show();
    }

    // ===== 탭 관리 =====

    private void CreateNewTabButton()
    {
        newTabButton = new Label
        {
            Text = "+",
            AutoSize = false,
            Width = LogicalToDeviceUnits(30),
            Height = LogicalToDeviceUnits(26),
            TextAlign = ContentAlignment.MiddleCenter,
            Cursor = Cursors.Hand,
            Margin = new Padding(2, 0, 0, 0),
            Font = new Font(Font.FontFamily, 12f, FontStyle.Bold)
        };
        newTabButton.Click += (_, _) => AddTab(YouTubeUrl);
        tabStrip.Controls.Add(newTabButton);
    }

    private void CreateTabMenu()
    {
        // 단축키는 기존 처리(ProcessCmdKey/주입 스크립트)가 맡으므로 표시만 한다.
        ToolStripMenuItem close = new("Close") { ShortcutKeyDisplayString = "Ctrl+W" };
        ToolStripMenuItem fullScreen = new("Full screen") { ShortcutKeyDisplayString = "F" };

        // 메뉴가 닫힌 뒤 실행되도록 메시지 루프로 미룬다(탭/메뉴 소유 컨트롤 정리와 겹치지 않게).
        close.Click += (_, _) =>
        {
            TabEntry? entry = _menuTab;
            if (entry is not null)
            {
                BeginInvoke(() =>
                {
                    if (_tabs.Contains(entry))
                    {
                        CloseTab(entry);
                    }
                });
            }
        };
        fullScreen.Click += (_, _) =>
        {
            TabEntry? entry = _menuTab;
            if (entry is not null)
            {
                BeginInvoke(() =>
                {
                    if (_tabs.Contains(entry))
                    {
                        // 해당 탭을 현재 탭으로 만든 뒤 'f' 키와 같은 효과를 낸다.
                        ActivateTab(entry);
                        _ = entry.Browser.PressFullScreenKeyAsync();
                    }
                });
            }
        };

        _tabMenu.Items.AddRange(new ToolStripItem[] { close, fullScreen });
        _tabMenu.Opening += (_, e) =>
        {
            Control? source = _tabMenu.SourceControl;
            _menuTab = _tabs.FirstOrDefault(t =>
                ReferenceEquals(t.Header, source) || ReferenceEquals(t.Title, source) || ReferenceEquals(t.Close, source));
            e.Cancel = _menuTab is null;
        };
    }

    private void AddTab(string url) => AddTabInternal(url);

    private (TabEntry Entry, Task Init) AddTabInternal(string url)
    {
        BrowserTab browser = new(_settings, _isDark) { Dock = DockStyle.Fill, Visible = false };
        browser.UrlChanged += Browser_UrlChanged;
        browser.TitleChanged += Browser_TitleChanged;
        browser.RecordingPhaseChanged += Browser_RecordingPhaseChanged;
        browser.CloseRequested += Browser_CloseRequested;
        browser.NewTabRequested += (_, _) => AddTab(YouTubeUrl);
        browser.NewWindowRequested += (_, _) => OpenNewWindow(YouTubeUrl);
        browser.OpenInNewTabRequested += (_, url) => AddTab(url);
        browser.OpenInNewWindowRequested += (_, url) => OpenNewWindow(url);
        browser.FullScreenToggleRequested += (_, _) => ToggleFullScreen();
        browser.FullScreenExitRequested += (_, _) => ExitFullScreen();
        browser.PrevTabRequested += (_, _) => ActivateRelativeTab(-1);
        browser.NextTabRequested += (_, _) => ActivateRelativeTab(1);
        if (_isFullScreen)
        {
            browser.SetChromeVisible(false);
        }

        contentPanel.Controls.Add(browser);

        Label title = new()
        {
            Text = "새 탭",
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(LogicalToDeviceUnits(8), 0, 0, 0),
            Cursor = Cursors.Hand
        };
        Label close = new()
        {
            Text = "×",
            AutoSize = false,
            Width = LogicalToDeviceUnits(24),
            Dock = DockStyle.Right,
            TextAlign = ContentAlignment.MiddleCenter,
            Cursor = Cursors.Hand,
            Font = new Font(Font.FontFamily, 10f, FontStyle.Bold)
        };
        Panel header = new()
        {
            Width = LogicalToDeviceUnits(190),
            Height = LogicalToDeviceUnits(26),
            Margin = new Padding(0, 0, LogicalToDeviceUnits(3), 0)
        };
        header.Controls.Add(title);
        header.Controls.Add(close);
        header.ContextMenuStrip = _tabMenu;
        title.ContextMenuStrip = _tabMenu;
        close.ContextMenuStrip = _tabMenu;

        TabEntry entry = new() { Browser = browser, Header = header, Title = title, Close = close };

        void Activate(object? s, EventArgs e) => ActivateTab(entry);
        header.Click += Activate;
        title.Click += Activate;
        close.Click += (_, _) => CloseTab(entry);

        tabStrip.Controls.Add(header);
        tabStrip.Controls.SetChildIndex(newTabButton, tabStrip.Controls.Count - 1); // + 는 항상 끝
        _tabs.Add(entry);

        Task init = _environment is null
            ? Task.CompletedTask
            : browser.InitializeAsync(_environment, url);
        ActivateTab(entry);
        return (entry, init);
    }

    private void ActivateTab(TabEntry entry)
    {
        _active = entry;
        UpdateTabVisibility();
        UpdateTabHeaders();
        UpdateAddressBar();

        // 활성 탭의 WebView로 키보드 포커스를 옮겨, 단축키가 올바른 탭으로 전달되게 한다.
        // (포커스가 이전 탭에 남아 Ctrl+W 등이 엉뚱한 탭을 닫는 문제 방지.)
        entry.Browser.FocusWeb();
    }

    /// <summary>현재 탭 기준으로 delta만큼 떨어진 탭으로 이동한다(양끝에서 순환).</summary>
    private void ActivateRelativeTab(int delta)
    {
        if (_active is null || _tabs.Count < 2)
        {
            return;
        }

        int i = _tabs.IndexOf(_active);
        if (i < 0)
        {
            return;
        }

        int n = _tabs.Count;
        int j = ((i + delta) % n + n) % n;
        ActivateTab(_tabs[j]);
    }

    /// <summary>
    /// 활성 탭은 보이고 맨 앞에 둔다. 비활성 탭은 녹화/대기 중(KeepAlive)이면 숨기지 않고
    /// 활성 탭 뒤에 두어 계속 재생·녹화되게 하고, 유휴 탭은 숨겨 재생을 멈춘다.
    /// </summary>
    private void UpdateTabVisibility()
    {
        foreach (TabEntry t in _tabs)
        {
            bool show = t == _active || t.Browser.KeepAlive;
            if (t.Browser.Visible != show)
            {
                t.Browser.Visible = show;
            }
        }

        _active?.Browser.BringToFront();
    }

    private void Browser_RecordingPhaseChanged(object? sender, EventArgs e) => UpdateTabVisibility();

    private void Browser_CloseRequested(object? sender, EventArgs e)
    {
        // Ctrl+W/Ctrl+F4는 항상 '현재 선택된 탭'을 닫는다.
        // 포커스가 다른 탭의 WebView에 남아 있어도 선택된 탭이 닫히도록 sender가 아닌 _active 기준으로 처리한다.
        TabEntry? entry = _active
            ?? _tabs.FirstOrDefault(t => ReferenceEquals(t.Browser, sender));
        if (entry is not null)
        {
            CloseTab(entry);
        }
    }

    private void CloseTab(TabEntry entry)
    {
        bool wasActive = _active == entry;
        int index = _tabs.IndexOf(entry);
        _tabs.Remove(entry);

        tabStrip.Controls.Remove(entry.Header);
        entry.Header.Dispose();
        contentPanel.Controls.Remove(entry.Browser);
        entry.Browser.Dispose();

        if (_tabs.Count == 0)
        {
            // 마지막 탭을 닫으면 이 창을 닫는다. 마지막 MyTube 창이면 MultiWindowContext가 프로세스를 끝낸다.
            // (탭 닫기 이벤트 처리 도중이므로 창 닫기는 메시지 루프로 미룬다.)
            _active = null;
            BeginInvoke(Close);
            return;
        }

        if (wasActive)
        {
            ActivateTab(_tabs[Math.Min(index, _tabs.Count - 1)]);
        }
    }

    private void Browser_UrlChanged(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, _active?.Browser))
        {
            UpdateAddressBar();
        }
    }

    private void Browser_TitleChanged(object? sender, EventArgs e)
    {
        foreach (TabEntry t in _tabs)
        {
            if (ReferenceEquals(t.Browser, sender))
            {
                t.Title.Text = t.Browser.TabTitle;
                break;
            }
        }
    }

    private void UpdateAddressBar()
    {
        if (_active is null || addressTextBox.Focused)
        {
            return;
        }

        addressTextBox.Text = _active.Browser.CurrentUrl;
    }

    private void UpdateTabHeaders()
    {
        foreach (TabEntry t in _tabs)
        {
            ApplyTabHeaderTheme(t, t == _active);
        }
    }

    private void ApplyTabHeaderTheme(TabEntry entry, bool active)
    {
        Color activeBg = _isDark ? DarkPalette.Surface : SystemColors.Window;
        Color inactiveBg = _isDark ? DarkPalette.Background : SystemColors.Control;
        Color activeText = _isDark ? DarkPalette.Text : SystemColors.ControlText;
        Color inactiveText = _isDark ? Color.FromArgb(170, 170, 170) : Color.FromArgb(90, 90, 90);

        Color bg = active ? activeBg : inactiveBg;
        entry.Header.BackColor = bg;
        entry.Title.BackColor = bg;
        entry.Close.BackColor = bg;
        entry.Title.ForeColor = active ? activeText : inactiveText;
        entry.Close.ForeColor = active ? activeText : inactiveText;
    }

    // ===== 주소줄 =====

    private void GoButton_Click(object? sender, EventArgs e) => NavigateToAddress();

    private void AddressTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            NavigateToAddress();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private void NavigateToAddress()
    {
        if (_active is null)
        {
            return;
        }

        string? url = NormalizeUrl(addressTextBox.Text);
        if (url is null)
        {
            return;
        }

        _active.Browser.NavigateTo(url);
        _active.Browser.FocusWeb();
    }

    private static string? NormalizeUrl(string raw)
    {
        string s = raw.Trim();
        if (s.Length == 0)
        {
            return null;
        }

        if (Uri.TryCreate(s, UriKind.Absolute, out Uri? uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return uri.AbsoluteUri;
        }

        if (Uri.TryCreate("https://" + s, UriKind.Absolute, out Uri? httpsUri) && httpsUri.Host.Contains('.'))
        {
            return httpsUri.AbsoluteUri;
        }

        return null;
    }

    private void ToolStrip_SizeChanged(object? sender, EventArgs e) => AdjustAddressBoxWidth();

    private void AdjustAddressBoxWidth()
    {
        int reserved = goButton.Width + goButton.Margin.Horizontal
            + addressTextBox.Margin.Horizontal + toolStrip.Padding.Horizontal + 4;
        int width = toolStrip.ClientSize.Width - reserved;
        if (width < 80)
        {
            width = 80;
        }

        if (addressTextBox.Width != width)
        {
            addressTextBox.Width = width;
        }
    }

    // ===== 메뉴 =====

    private void NewTabMenuItem_Click(object? sender, EventArgs e) => AddTab(YouTubeUrl);

    private void NewWindowMenuItem_Click(object? sender, EventArgs e) => OpenNewWindow(YouTubeUrl);

    private void ExitMenuItem_Click(object? sender, EventArgs e) => Close();

    private void SettingsMenuItem_Click(object? sender, EventArgs e)
    {
        using SettingsForm form = new(_settings, _isDark);
        form.ShowDialog(this);
    }

    private void ExtensionMenuItem_Click(object? sender, EventArgs e)
    {
        if (_active?.Browser.Core is not { } core)
        {
            return;
        }

        using ExtensionsForm form = new(core, _isDark);
        form.ShowDialog(this);
    }

    private void AboutMenuItem_Click(object? sender, EventArgs e)
    {
        string version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        MessageBox.Show(
            this,
            $"MyTube\n버전 {version}\n\nWebView2로 YouTube를 호스팅하는 데스크톱 앱입니다.",
            "정보", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private async void UpdateMenuItem_Click(object? sender, EventArgs e)
    {
        updateMenuItem.Enabled = false;
        updateMenuItem.Text = "업데이트 확인 중...";
        try
        {
            await Updater.CheckAndUpdateAsync(this, _isDark);
        }
        finally
        {
            updateMenuItem.Text = "최신 버전 업데이트(&U)...";
            updateMenuItem.Enabled = true;
        }
    }

    // ===== 테마 =====

    private void DarkThemeMenuItem_CheckedChanged(object? sender, EventArgs e)
    {
        bool dark = darkThemeMenuItem.Checked;
        ApplyChromeTheme(dark);
        _settings.DarkTheme = dark;
        _settings.Save();
    }

    private void PlaybackModeItem_Click(object? sender, EventArgs e)
    {
        PlaybackMode mode =
            ReferenceEquals(sender, playbackYoutubeItem) ? PlaybackMode.YouTube :
            ReferenceEquals(sender, playbackLoopItem) ? PlaybackMode.SingleLoop :
            PlaybackMode.Single;

        UpdatePlaybackChecks(mode);
        _settings.PlaybackMode = mode;
        _settings.Save();

        foreach (TabEntry t in _tabs)
        {
            _ = t.Browser.SetPlaybackModeAsync(mode);
        }
    }

    private void UpdatePlaybackChecks(PlaybackMode mode)
    {
        playbackYoutubeItem.Checked = mode == PlaybackMode.YouTube;
        playbackSingleItem.Checked = mode == PlaybackMode.Single;
        playbackLoopItem.Checked = mode == PlaybackMode.SingleLoop;
    }

    private void ApplyChromeTheme(bool dark)
    {
        _isDark = dark;

        if (dark)
        {
            RadioMenuRenderer darkRenderer = new(new DarkColorTable());
            BackColor = DarkPalette.Background;

            menuStrip.Renderer = darkRenderer;
            menuStrip.BackColor = DarkPalette.Background;
            menuStrip.ForeColor = DarkPalette.Text;
            ApplyMenuForeColor(menuStrip.Items, DarkPalette.Text);

            _tabMenu.Renderer = darkRenderer;
            _tabMenu.BackColor = DarkPalette.Background;
            _tabMenu.ForeColor = DarkPalette.Text;
            ApplyMenuForeColor(_tabMenu.Items, DarkPalette.Text);

            toolStrip.Renderer = darkRenderer;
            toolStrip.BackColor = DarkPalette.Background;
            toolStrip.ForeColor = DarkPalette.Text;
            goButton.ForeColor = DarkPalette.Text;
            addressTextBox.BackColor = DarkPalette.Surface;
            addressTextBox.ForeColor = DarkPalette.Text;

            tabStrip.BackColor = DarkPalette.Background;
            contentPanel.BackColor = DarkPalette.Background;
            newTabButton.ForeColor = DarkPalette.Text;
            newTabButton.BackColor = DarkPalette.Background;
        }
        else
        {
            RadioMenuRenderer lightRenderer = new();
            BackColor = SystemColors.Control;

            menuStrip.Renderer = lightRenderer;
            menuStrip.BackColor = SystemColors.Control;
            menuStrip.ForeColor = SystemColors.ControlText;
            ApplyMenuForeColor(menuStrip.Items, SystemColors.ControlText);

            _tabMenu.Renderer = lightRenderer;
            _tabMenu.BackColor = SystemColors.Control;
            _tabMenu.ForeColor = SystemColors.ControlText;
            ApplyMenuForeColor(_tabMenu.Items, SystemColors.ControlText);

            toolStrip.Renderer = lightRenderer;
            toolStrip.BackColor = SystemColors.Control;
            toolStrip.ForeColor = SystemColors.ControlText;
            goButton.ForeColor = SystemColors.ControlText;
            addressTextBox.BackColor = SystemColors.Window;
            addressTextBox.ForeColor = SystemColors.WindowText;

            tabStrip.BackColor = SystemColors.Control;
            contentPanel.BackColor = SystemColors.Control;
            newTabButton.ForeColor = SystemColors.ControlText;
            newTabButton.BackColor = SystemColors.Control;
        }

        UpdateTabHeaders();
        foreach (TabEntry t in _tabs)
        {
            t.Browser.ApplyTheme(dark);
        }

        if (IsHandleCreated)
        {
            WindowTheme.Apply(Handle, dark);
        }
    }

    private static void ApplyMenuForeColor(ToolStripItemCollection items, Color color)
    {
        foreach (ToolStripItem item in items)
        {
            item.ForeColor = color;
            if (item is ToolStripMenuItem menuItem && menuItem.HasDropDownItems)
            {
                ApplyMenuForeColor(menuItem.DropDownItems, color);
            }
        }
    }
}
