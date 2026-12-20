using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace MyTube;

public partial class MainForm : Form
{
    private const string YouTubeUrl = "https://www.youtube.com";

    private readonly AppSettings _settings = AppSettings.Load();
    private bool _isDark;

    // WebView2 환경은 모든 MyTube 창이 공유한다(같은 사용자 데이터 폴더/브라우저 프로세스).
    private static Task<CoreWebView2Environment>? s_environmentTask;

    // 설치 확장 복원은 프로세스당 한 번(첫 창의 첫 탭 준비 후).
    private static bool s_extensionsRestored;

    private CoreWebView2Environment? _environment;
    private readonly List<TabEntry> _tabs = new();
    private TabEntry? _active;

    // 타이틀바 표시용 현재 버전(예: "1.0.59"). 새 버전 안내 문구를 붙여 Text를 구성한다.
    private readonly string _version;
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

    // 창 간 도킹: 최초 생성된 창을 '메인'으로 삼는다. 메인이 아닌 창은 제목바 시스템 메뉴에
    // "Docking to Main Window"를 추가하고, 선택하면 그 창의 탭을 메인 창으로 되돌린다.
    private static MainForm? s_primary;
    private readonly bool _detached;   // 탭 분리로 만들어진(초기 탭을 열지 않는) 창
    private bool _suppressSave;        // 도킹으로 비워져 닫히는 창은 세션을 저장하지 않는다

    // 제목바 시스템 메뉴에 추가하는 도킹 명령 id(하위 4비트는 시스템이 쓰므로 16의 배수).
    private const int DockCommandId = 0x1EE0;
    private const int WM_SYSCOMMAND = 0x0112;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCAPTION = 2;
    private const int MF_STRING = 0x0000;
    private const int MF_SEPARATOR = 0x0800;

    [DllImport("user32.dll")]
    private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(IntPtr hMenu, int uFlags, int uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    // 탭 머리글 드래그로 순서 변경/창 분리.
    private TabEntry? _dragEntry;
    private Point _dragStartScreen;
    private bool _dragging;

    // 작업 표시줄 창 미리보기의 미디어 제어 버튼(이전/재생·일시정지/다음).
    private TaskbarMediaButtons? _thumb;

    // DeskInfo 프로젝트가 정의한 전역(RegisterWindowMessage) 테마 연동 메시지.
    //   GET: DeskInfo에 보내면 wParam의 HWND로 SET을 답한다.
    //   SET: wParam 1=다크 / 0=라이트. DeskInfo 설정이 바뀔 때마다 모든 최상위 창에 브로드캐스트된다.
    private static readonly uint WM_USER_GET_CURRENT_THEME = RegisterWindowMessage("sysnet.DeskInfo.GetCurrentTheme");
    private static readonly uint WM_USER_SET_CURRENT_THEME = RegisterWindowMessage("sysnet.DeskInfo.SetCurrentTheme");
    private static readonly IntPtr HWND_BROADCAST = new(0xFFFF);

    // DeskInfo가 마지막으로 알려준 다크 여부('기본' 모드의 테마 결정에 사용). null이면 아직 모름.
    private static bool? s_deskInfoDark;

    // WM_USER_SET_CURRENT_THEME의 lParam으로 받은 DeskInfo 창 핸들(WM_COPYDATA 전송 대상).
    private static IntPtr s_deskInfoWindow;

    // 첫 메인 창에서 DeskInfo에 현재 테마를 한 번만 질의한다.
    private static bool s_themeRequested;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private sealed class TabEntry
    {
        public required BrowserTab Browser { get; init; }
        public required Panel Header { get; init; }
        public required Label Title { get; init; }
        public required Label Close { get; init; }
    }

    /// <param name="restoreSession">true면 지난 종료 때의 탭들을 복원한다(앱 시작 시 첫 창).</param>
    /// <param name="detached">true면 초기 탭을 열지 않는다(탭 분리로 생성되어 곧 탭을 넘겨받는 창).</param>
    internal MainForm(SplashForm? splash = null, string? initialUrl = null, bool restoreSession = false, bool detached = false)
    {
        // 최초로 생성되는 창을 '메인 창'으로 기억한다(도킹 대상).
        s_primary ??= this;

        _splash = splash;
        _initialUrl = string.IsNullOrEmpty(initialUrl) ? YouTubeUrl : initialUrl;
        _restoreSession = restoreSession;
        _detached = detached;

        InitializeComponent();
        AppIcon.Apply(this);

        // 타이틀바에 버전 표시(예: "MyTube v1.0.41"). 새 버전이 확인되면 안내 문구가 덧붙는다.
        _version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        UpdateTitle();
        UpdateChecker.Changed += OnUpdateAvailabilityChanged;

        // 준비될 때까지 메인 창은 숨긴다(스플래시만 보이도록). 핸들은 생성되므로 WebView2 초기화 가능.
        if (_splash is not null)
        {
            Opacity = 0;
        }

        // 창 표시 전에 테마를 미리 적용(라이트 플래시 방지). 테마 모드 메뉴 체크를 반영하고
        // 현재 모드에 따른 실제 다크 여부를 계산한다.
        UpdateThemeChecks(_settings.ThemeMode);
        _isDark = EffectiveDark(_settings.ThemeMode);

        // 저장된 재생 모드 복원(체크 표시만, 저장/탭 적용은 하지 않음).
        UpdatePlaybackChecks(_settings.PlaybackMode);

        CreateNewTabButton();
        CreateTabMenu();
        ApplyChromeTheme(_isDark);

        // 탭이 넘칠 때 생기는 가로 스크롤바의 테마. 핸들이 (다시) 만들어질 때마다 적용한다.
        tabStrip.HandleCreated += (_, _) => WindowTheme.ApplyScrollBars(tabStrip, _isDark);

        _edgeTimer.Tick += EdgeTimer_Tick;

        // 닫힐 때 이 창의 탭들과 현재 탭을 기억한다(마지막으로 닫힌 창 기준).
        // 마지막 탭을 닫아 창이 닫힌 경우엔 빈 목록이 저장되어 다음 실행은 홈으로 시작한다.
        FormClosing += (_, _) =>
        {
            if (!_suppressSave)
            {
                SaveSession();
            }
        };
        FormClosed += (_, _) =>
        {
            // 메인 창이 닫히면 남아 있는 다른 창을 새 메인으로 승격한다(도킹 대상 유지).
            if (ReferenceEquals(s_primary, this))
            {
                s_primary = Application.OpenForms.OfType<MainForm>()
                    .FirstOrDefault(f => !ReferenceEquals(f, this) && !f.IsDisposed);
            }

            UpdateChecker.Changed -= OnUpdateAvailabilityChanged;
            _edgeTimer.Dispose();
            _exitButton?.Dispose();
            _tabMenu.Dispose();
            _thumb?.Dispose();

            // 마지막 창이면, 이어지는 창 파괴가 OS 안에서 멈춰도 프로세스가 남지 않게 한다.
            // 세션은 FormClosing에서 이미 저장했고, 외부에 남는 것(DeskInfo 등록, 트레이 아이콘)은 여기서 먼저 정리한다.
            if (s_primary is null)
            {
                ShutdownWatchdog.Arm(TimeSpan.FromSeconds(5));
                DeskInfoIntegration.OnExit();
                WindowsToast.Dispose();
            }
        };
    }

    /// <summary>타이틀바 텍스트를 구성한다. 새 버전이 확인되면 안내 문구를 덧붙인다.</summary>
    private void UpdateTitle()
    {
        string suffix = UpdateChecker.NewerVersion is { } newer
            ? $"   —   새 버전 v{newer} 있음 (도움말 → 최신 버전 업데이트)"
            : string.Empty;
        Text = $"MyTube v{_version}{suffix}";
    }

    // 백그라운드 업데이트 확인 결과가 바뀌면(UI 스레드) 타이틀바를 갱신한다.
    private void OnUpdateAvailabilityChanged()
    {
        if (!IsDisposed)
        {
            UpdateTitle();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowTheme.Apply(Handle, _isDark);

        // 메인이 아닌 창은 제목바 시스템 메뉴에 "Docking to Main Window"를 추가한다.
        if (!ReferenceEquals(s_primary, this))
        {
            IntPtr sysMenu = GetSystemMenu(Handle, false);
            if (sysMenu != IntPtr.Zero)
            {
                AppendMenu(sysMenu, MF_SEPARATOR, 0, null);
                AppendMenu(sysMenu, MF_STRING, DockCommandId, "Docking to Main Window");
            }
        }

        // 작업 표시줄 미리보기의 미디어 버튼을 현재 핸들에 맞춰 (재)구성한다.
        // (FormBorderStyle 변경 등으로 핸들이 재생성되면 다시 호출된다.)
        _thumb?.Dispose();
        _thumb = new TaskbarMediaButtons(
            Handle,
            onPrev: () => { _ = _active?.Browser.PlayPreviousAsync(); },
            onPlayPause: () => { _ = _active?.Browser.TogglePlayPauseAsync(); },
            onNext: () => { _ = _active?.Browser.PlayNextAsync(); });
    }

    protected override void WndProc(ref Message m)
    {
        // DeskInfo가 보내는 테마 설정 메시지(wParam 1=다크 / 0=라이트, lParam=DeskInfo 창 핸들).
        if (WM_USER_SET_CURRENT_THEME != 0 && (uint)m.Msg == WM_USER_SET_CURRENT_THEME)
        {
            s_deskInfoWindow = m.LParam;                       // DeskInfo 창 핸들 보관
            DeskInfoIntegration.OnDeskInfoWindowKnown(m.LParam); // 프로세스 등록(WM_COPYDATA)
            OnDeskInfoThemeMessage(m.WParam != IntPtr.Zero);
            return;
        }

        // 제목바 시스템 메뉴의 "Docking to Main Window" 선택 처리.
        if (m.Msg == WM_SYSCOMMAND && ((int)m.WParam & 0xFFF0) == DockCommandId)
        {
            DockAllTabsToMain();
            return;
        }

        // 작업 표시줄 미디어 버튼 생성/클릭 메시지 처리.
        if (_thumb is not null && _thumb.HandleMessage(ref m))
        {
            return;
        }

        base.WndProc(ref m);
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

        // 실행 직후 1회 + 1일 간격으로 최신 버전 확인(최초 1회만 시작, UI 스레드 기준).
        UpdateChecker.Start();

        // 첫 메인 창이 뜰 때 DeskInfo에 현재 테마를 질의한다(브로드캐스트, wParam=이 창 핸들).
        // DeskInfo가 실행 중이면 WM_USER_SET_CURRENT_THEME로 답하고, '기본' 모드면 그 값으로 전환된다.
        if (!s_themeRequested && ReferenceEquals(s_primary, this) && WM_USER_GET_CURRENT_THEME != 0)
        {
            s_themeRequested = true;
            PostMessage(HWND_BROADCAST, WM_USER_GET_CURRENT_THEME, Handle, IntPtr.Zero);
        }

        try
        {
            _environment = await (s_environmentTask ??= CreateEnvironmentAsync());

            // 분리로 생성된 창은 넘겨받을 탭이 있으므로 초기 탭을 열지 않는다.
            if (!_detached)
            {
                // 현재 탭의 WebView2가 준비될 때까지 기다린 뒤 스플래시를 닫는다.
                await OpenInitialTabsAsync();
                await RestoreExtensionsAsync();
            }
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

    /// <summary>
    /// 빠진 확장을 MyTube 보관 사본으로 다시 설치한다(<see cref="ExtensionStore"/>).
    /// 다시 설치된 게 있으면 이미 열린 탭에 적용되도록 새로고침한다.
    /// </summary>
    private async Task RestoreExtensionsAsync()
    {
        if (s_extensionsRestored || _active?.Browser.Core is not { } core)
        {
            return;
        }

        s_extensionsRestored = true;
        try
        {
            if (await ExtensionStore.RestoreAsync(core.Profile) > 0)
            {
                foreach (TabEntry t in _tabs)
                {
                    t.Browser.Reload();
                }
            }
        }
        catch (Exception)
        {
            // 확장 복원 실패는 앱 사용을 막지 않는다.
        }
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
        TabEntry entry = AttachTab(browser);

        Task init = _environment is null
            ? Task.CompletedTask
            : browser.InitializeAsync(_environment, url);
        ActivateTab(entry);
        return (entry, init);
    }

    /// <summary>
    /// 이미 만들어진(또는 다른 창에서 넘어온) <paramref name="browser"/>를 이 창의 탭으로 붙인다.
    /// 이벤트 구독, 콘텐츠 패널/탭 머리글 추가, 드래그 배선을 담당한다. 초기화·활성화는 호출자가 한다.
    /// </summary>
    private TabEntry AttachTab(BrowserTab browser)
    {
        SubscribeBrowser(browser);
        browser.Dock = DockStyle.Fill;
        browser.Visible = false;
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

        // 드래그로 순서 변경/창 분리(머리글 패널과 제목 레이블에서 끌 수 있게 한다).
        header.MouseDown += TabHeader_MouseDown;
        header.MouseMove += TabHeader_MouseMove;
        header.MouseUp += TabHeader_MouseUp;
        title.MouseDown += TabHeader_MouseDown;
        title.MouseMove += TabHeader_MouseMove;
        title.MouseUp += TabHeader_MouseUp;

        tabStrip.Controls.Add(header);
        tabStrip.Controls.SetChildIndex(newTabButton, tabStrip.Controls.Count - 1); // + 는 항상 끝
        _tabs.Add(entry);

        // 넘겨받은 탭이면 제목을 즉시 반영한다.
        if (browser.Core is not null)
        {
            title.Text = browser.TabTitle;
        }

        return entry;
    }

    private void SubscribeBrowser(BrowserTab browser)
    {
        browser.UrlChanged += Browser_UrlChanged;
        browser.TitleChanged += Browser_TitleChanged;
        browser.RecordingPhaseChanged += Browser_RecordingPhaseChanged;
        browser.CloseRequested += Browser_CloseRequested;
        browser.NewTabRequested += Browser_NewTabRequested;
        browser.NewWindowRequested += Browser_NewWindowRequested;
        browser.OpenInNewTabRequested += Browser_OpenInNewTabRequested;
        browser.OpenInNewWindowRequested += Browser_OpenInNewWindowRequested;
        browser.FullScreenToggleRequested += Browser_FullScreenToggleRequested;
        browser.FullScreenExitRequested += Browser_FullScreenExitRequested;
        browser.PrevTabRequested += Browser_PrevTabRequested;
        browser.NextTabRequested += Browser_NextTabRequested;
        browser.PlaybackStateChanged += Browser_PlaybackStateChanged;
    }

    private void UnsubscribeBrowser(BrowserTab browser)
    {
        browser.UrlChanged -= Browser_UrlChanged;
        browser.TitleChanged -= Browser_TitleChanged;
        browser.RecordingPhaseChanged -= Browser_RecordingPhaseChanged;
        browser.CloseRequested -= Browser_CloseRequested;
        browser.NewTabRequested -= Browser_NewTabRequested;
        browser.NewWindowRequested -= Browser_NewWindowRequested;
        browser.OpenInNewTabRequested -= Browser_OpenInNewTabRequested;
        browser.OpenInNewWindowRequested -= Browser_OpenInNewWindowRequested;
        browser.FullScreenToggleRequested -= Browser_FullScreenToggleRequested;
        browser.FullScreenExitRequested -= Browser_FullScreenExitRequested;
        browser.PrevTabRequested -= Browser_PrevTabRequested;
        browser.NextTabRequested -= Browser_NextTabRequested;
        browser.PlaybackStateChanged -= Browser_PlaybackStateChanged;
    }

    private void Browser_NewTabRequested(object? sender, EventArgs e) => AddTab(YouTubeUrl);
    private void Browser_NewWindowRequested(object? sender, EventArgs e) => OpenNewWindow(YouTubeUrl);
    private void Browser_OpenInNewTabRequested(object? sender, string url) => AddTab(url);
    private void Browser_OpenInNewWindowRequested(object? sender, string url) => OpenNewWindow(url);
    private void Browser_FullScreenToggleRequested(object? sender, EventArgs e) => ToggleFullScreen();
    private void Browser_FullScreenExitRequested(object? sender, EventArgs e) => ExitFullScreen();
    private void Browser_PrevTabRequested(object? sender, EventArgs e) => ActivateRelativeTab(-1);
    private void Browser_NextTabRequested(object? sender, EventArgs e) => ActivateRelativeTab(1);

    private void Browser_PlaybackStateChanged(object? sender, bool playing)
    {
        // 작업 표시줄 버튼은 현재 활성 탭의 재생 상태만 반영한다.
        if (ReferenceEquals(sender, _active?.Browser))
        {
            _thumb?.SetPlaying(playing);
        }
    }

    // ===== 탭 드래그: 순서 변경 / 창 분리 / 도킹 =====

    private TabEntry? FindEntryByHeaderControl(object? control) =>
        _tabs.FirstOrDefault(t =>
            ReferenceEquals(t.Header, control) || ReferenceEquals(t.Title, control) || ReferenceEquals(t.Close, control));

    private void TabHeader_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        TabEntry? entry = FindEntryByHeaderControl(sender);
        if (entry is null)
        {
            return;
        }

        _dragEntry = entry;
        _dragStartScreen = Cursor.Position;
        _dragging = false;
        ActivateTab(entry);
    }

    private void TabHeader_MouseMove(object? sender, MouseEventArgs e)
    {
        if (_dragEntry is null || (e.Button & MouseButtons.Left) == 0)
        {
            return;
        }

        Point now = Cursor.Position;
        if (!_dragging)
        {
            Size threshold = SystemInformation.DragSize;
            if (Math.Abs(now.X - _dragStartScreen.X) < threshold.Width
                && Math.Abs(now.Y - _dragStartScreen.Y) < threshold.Height)
            {
                return;
            }

            _dragging = true;
        }

        // 탭 영역(여유 포함)을 벗어나면 별도 창으로 분리한다(탭이 2개 이상일 때만).
        Rectangle stripScreen = tabStrip.RectangleToScreen(tabStrip.ClientRectangle);
        int margin = LogicalToDeviceUnits(48);
        Rectangle detachZone = Rectangle.Inflate(stripScreen, margin, margin);
        if (!detachZone.Contains(now) && _tabs.Count >= 2)
        {
            TabEntry entry = _dragEntry;
            EndDrag(sender);
            DetachTabToWindow(entry, now);
            return;
        }

        ReorderDuringDrag(now);
    }

    private void TabHeader_MouseUp(object? sender, MouseEventArgs e) => EndDrag(sender);

    private void EndDrag(object? sender)
    {
        if (sender is Control c)
        {
            c.Capture = false;
        }

        _dragEntry = null;
        _dragging = false;
    }

    /// <summary>드래그 중 커서 X 위치에 맞춰 드래그 중인 탭의 순서를 즉시 바꾼다.</summary>
    private void ReorderDuringDrag(Point screen)
    {
        if (_dragEntry is null)
        {
            return;
        }

        Point local = tabStrip.PointToClient(screen);
        int target = _tabs.Count - 1;
        for (int i = 0; i < _tabs.Count; i++)
        {
            Control h = _tabs[i].Header;
            if (local.X < h.Left + h.Width / 2)
            {
                target = i;
                break;
            }
        }

        int current = _tabs.IndexOf(_dragEntry);
        if (current < 0 || current == target)
        {
            return;
        }

        _tabs.RemoveAt(current);
        _tabs.Insert(target, _dragEntry);

        tabStrip.SuspendLayout();
        for (int i = 0; i < _tabs.Count; i++)
        {
            tabStrip.Controls.SetChildIndex(_tabs[i].Header, i);
        }

        tabStrip.Controls.SetChildIndex(newTabButton, _tabs.Count); // + 는 항상 끝
        tabStrip.ResumeLayout();
    }

    /// <summary>이 창에서 <paramref name="entry"/>를 떼어내(브라우저는 유지) 새 창으로 옮긴다.</summary>
    private void DetachTabToWindow(TabEntry entry, Point screenCursor)
    {
        BrowserTab browser = entry.Browser;
        bool wasActive = ReferenceEquals(_active, entry);
        int index = _tabs.IndexOf(entry);

        // 이 창에서 분리(브라우저는 Dispose하지 않는다).
        _tabs.Remove(entry);
        UnsubscribeBrowser(browser);
        tabStrip.Controls.Remove(entry.Header);
        entry.Header.Dispose();              // 머리글 컨트롤은 창마다 새로 만들므로 폐기
        contentPanel.Controls.Remove(browser);

        // 새 창을 커서 근처에 띄우고(제목바가 커서 아래 오도록), 브라우저를 넘긴다.
        MainForm window = new(detached: true)
        {
            StartPosition = FormStartPosition.Manual,
            Size = Size
        };
        window.Location = new Point(screenCursor.X - LogicalToDeviceUnits(90), screenCursor.Y - LogicalToDeviceUnits(12));
        window.Show();
        window.AdoptTab(browser);

        // 남은 탭 정리.
        if (wasActive && _tabs.Count > 0)
        {
            ActivateTab(_tabs[Math.Min(index, _tabs.Count - 1)]);
        }

        // 사용자가 계속 버튼을 누르고 있으므로, 새 창이 커서를 따라오게 한다(크롬식 분리감).
        window.BeginWindowDragFromCaption();
    }

    /// <summary>다른 창에서 넘어온 브라우저를 이 창의 새 탭으로 받아 활성화한다.</summary>
    internal void AdoptTab(BrowserTab browser)
    {
        browser.ApplyTheme(_isDark);
        TabEntry entry = AttachTab(browser);
        ActivateTab(entry);
        UpdateTabHeaders();
    }

    /// <summary>창을 시스템 이동 루프에 넣어 커서를 따라 움직이게 한다(분리 직후 연속 드래그).</summary>
    public void BeginWindowDragFromCaption()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    /// <summary>이 창(비(非)메인)의 모든 탭을 메인 창으로 옮기고 이 창을 닫는다.</summary>
    private void DockAllTabsToMain()
    {
        MainForm? target = DockTarget();
        if (target is null || ReferenceEquals(target, this))
        {
            return;
        }

        foreach (TabEntry entry in _tabs.ToList())
        {
            BrowserTab browser = entry.Browser;
            _tabs.Remove(entry);
            UnsubscribeBrowser(browser);
            tabStrip.Controls.Remove(entry.Header);
            entry.Header.Dispose();
            contentPanel.Controls.Remove(browser);
            target.AdoptTab(browser);
        }

        _active = null;
        _suppressSave = true; // 비워져 닫히는 창이므로 세션을 덮어쓰지 않는다
        Close();

        target.Activate();
    }

    /// <summary>도킹 대상 창(메인 창, 없으면 자신 외의 다른 창).</summary>
    private MainForm? DockTarget()
    {
        if (s_primary is { IsDisposed: false } primary && !ReferenceEquals(primary, this))
        {
            return primary;
        }

        return Application.OpenForms.OfType<MainForm>()
            .FirstOrDefault(f => !ReferenceEquals(f, this) && !f.IsDisposed);
    }

    private void ActivateTab(TabEntry entry)
    {
        _active = entry;
        UpdateTabVisibility();
        UpdateTabHeaders();
        UpdateAddressBar();

        // 작업 표시줄 미디어 버튼을 새 활성 탭의 재생 상태로 맞춘다.
        _thumb?.SetPlaying(entry.Browser.IsPlaying);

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
        using AboutForm form = new(version, _isDark);
        form.ShowDialog(this);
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

    private void ThemeModeItem_Click(object? sender, EventArgs e)
    {
        ThemeMode mode =
            ReferenceEquals(sender, themeLightItem) ? ThemeMode.Light :
            ReferenceEquals(sender, themeDarkItem) ? ThemeMode.Dark :
            ThemeMode.Default;

        UpdateThemeChecks(mode);
        _settings.ThemeMode = mode;

        bool dark = EffectiveDark(mode);
        _settings.DarkTheme = dark;
        _settings.Save();

        ApplyChromeTheme(dark);
    }

    private void UpdateThemeChecks(ThemeMode mode)
    {
        themeLightItem.Checked = mode == ThemeMode.Light;
        themeDarkItem.Checked = mode == ThemeMode.Dark;
        themeDefaultItem.Checked = mode == ThemeMode.Default;
    }

    /// <summary>현재 테마 모드에 따른 실제 다크 여부를 계산한다('기본'은 DeskInfo 값 → 없으면 마지막 적용값).</summary>
    private bool EffectiveDark(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => false,
        ThemeMode.Dark => true,
        _ => s_deskInfoDark ?? _settings.DarkTheme,
    };

    /// <summary>DeskInfo가 알려준 테마를 반영한다. '기본' 모드에서만 실제 전환한다.</summary>
    private void OnDeskInfoThemeMessage(bool dark)
    {
        s_deskInfoDark = dark;

        if (_settings.ThemeMode != ThemeMode.Default)
        {
            return; // Light/Dark 고정 모드에서는 무시.
        }

        if (dark != _isDark)
        {
            _settings.DarkTheme = dark;
            ApplyChromeTheme(dark);
        }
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
        WindowTheme.ApplyScrollBars(tabStrip, dark);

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
