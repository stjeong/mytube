using System.Drawing;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using WebView2Control = Microsoft.Web.WebView2.WinForms.WebView2;

namespace MyTube;

/// <summary>
/// 탭 하나: 녹화 툴바 + WebView2. 녹화·다운로드·MP4 변환·단축키·웹 테마를
/// 자체적으로 처리한다. 주소/제목 변경은 이벤트로 알려 MainForm이 주소줄과
/// 탭 머리글을 갱신하도록 한다.
/// </summary>
internal sealed class BrowserTab : UserControl
{
    public event EventHandler? UrlChanged;
    public event EventHandler? TitleChanged;
    public event EventHandler? RecordingPhaseChanged;

    /// <summary>탭 내부(WebView2 포커스)에서 Ctrl+W 또는 Ctrl+F4로 탭 닫기를 요청할 때 발생.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>탭 내부(WebView2 포커스)에서 Ctrl+T로 새 탭을 요청할 때 발생.</summary>
    public event EventHandler? NewTabRequested;

    /// <summary>탭 내부(WebView2 포커스)에서 Ctrl+N으로 새 MyTube 창을 요청할 때 발생.</summary>
    public event EventHandler? NewWindowRequested;

    /// <summary>링크 컨텍스트 메뉴의 "Open link in new tab"을 선택했을 때 발생. 인자는 링크 URL.</summary>
    public event EventHandler<string>? OpenInNewTabRequested;

    /// <summary>링크 컨텍스트 메뉴의 "Open link in new window"를 선택했을 때 발생. 인자는 링크 URL.</summary>
    public event EventHandler<string>? OpenInNewWindowRequested;

    /// <summary>탭 내부(WebView2 포커스)에서 F11로 전체 화면 전환을 요청할 때 발생.</summary>
    public event EventHandler? FullScreenToggleRequested;

    /// <summary>탭 내부(WebView2 포커스)에서 ESC 또는 플레이어 전체 화면 해제로 전체 화면 해제를 요청할 때 발생.</summary>
    public event EventHandler? FullScreenExitRequested;

    /// <summary>탭 내부(WebView2 포커스)에서 Ctrl+PgUp으로 이전 탭 이동을 요청할 때 발생.</summary>
    public event EventHandler? PrevTabRequested;

    /// <summary>탭 내부(WebView2 포커스)에서 Ctrl+PgDown으로 다음 탭 이동을 요청할 때 발생.</summary>
    public event EventHandler? NextTabRequested;

    /// <summary>본편 영상의 재생/일시정지 상태가 바뀔 때 발생(인자 true=재생 중). 작업 표시줄 버튼 토글용.</summary>
    public event EventHandler<bool>? PlaybackStateChanged;

    /// <summary>본편 영상이 현재 재생 중인지(마지막으로 보고된 상태).</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>
    /// 녹화 중이거나 재생 대기(Armed) 중인지 여부. true면 비활성 탭이어도 숨기지 않아
    /// 백그라운드에서 재생·녹화가 계속되게 한다.
    /// </summary>
    public bool KeepAlive => _recordPhase != RecordingPhase.Idle;

    private readonly AppSettings _settings;
    private bool _isDark;
    private string? _controlScriptId;

    private readonly ToolStrip recordToolStrip;
    private readonly ToolStripButton recordButton;
    private readonly ToolStripLabel recordStatusLabel;
    private readonly WebView2Control webView = new();

    private bool _recordable = true;           // 현재 페이지 영상의 녹화 가능 여부(자동 판별)
    private string? _unrecordableHint;         // 녹화 불가 사유(툴팁/상태 표시)

    private RecordingPhase _recordPhase = RecordingPhase.Idle;
    private DateTime _recordStart;             // 현재 녹화 구간(재생 중)이 시작된 시각
    private TimeSpan _recordAccrued;           // 일시정지 전까지 누적된 녹화 시간
    private readonly System.Windows.Forms.Timer _recordTimer = new() { Interval = 500 };

    private static readonly Color RecordingColor = Color.FromArgb(220, 60, 60);
    private static readonly Color ArmedColor = Color.FromArgb(210, 150, 40);

    private enum RecordingPhase { Idle, Armed, Recording, Paused }

    public BrowserTab(AppSettings settings, bool dark)
    {
        _settings = settings;
        _isDark = dark;

        recordButton = new ToolStripButton
        {
            Text = "● 녹화",
            DisplayStyle = ToolStripItemDisplayStyle.Text,
            ToolTipText = "재생 중인 동영상 녹화 시작/중지 (Ctrl+R)"
        };
        recordButton.Click += RecordButton_Click;
        recordStatusLabel = new ToolStripLabel { Text = string.Empty };

        recordToolStrip = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
        recordToolStrip.Items.AddRange(new ToolStripItem[] { recordButton, recordStatusLabel });

        webView.Dock = DockStyle.Fill;

        Controls.Add(webView);
        Controls.Add(recordToolStrip);

        _recordTimer.Tick += RecordTimer_Tick;

        ApplyTheme(dark);
    }

    // ===== 공개 API =====

    public CoreWebView2? Core => webView.CoreWebView2;

    public string CurrentUrl => Core?.Source ?? string.Empty;

    public string TabTitle
    {
        get
        {
            string t = Core?.DocumentTitle ?? string.Empty;
            if (t.EndsWith(" - YouTube", StringComparison.Ordinal))
            {
                t = t[..^" - YouTube".Length];
            }

            return string.IsNullOrWhiteSpace(t) ? "새 탭" : t;
        }
    }

    public async Task InitializeAsync(CoreWebView2Environment environment, string initialUrl)
    {
        await webView.EnsureCoreWebView2Async(environment);

        Core!.SourceChanged += (_, _) => UrlChanged?.Invoke(this, EventArgs.Empty);
        Core.DocumentTitleChanged += (_, _) => TitleChanged?.Invoke(this, EventArgs.Empty);
        Core.DownloadStarting += CoreWebView2_DownloadStarting;
        Core.WebMessageReceived += CoreWebView2_WebMessageReceived;
        Core.ContextMenuRequested += CoreWebView2_ContextMenuRequested;

        // Ctrl+R 등 단축키를 쓰기 위해 브라우저 가속키를 끄고 키 리스너를 주입.
        Core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        await Core.AddScriptToExecuteOnDocumentCreatedAsync(ShortcutScript);

        // 재생 완료 처리(녹화 자동 중지 + 재생 모드별 다음 영상 전환 제어) 스크립트 주입.
        _controlScriptId = await Core.AddScriptToExecuteOnDocumentCreatedAsync(
            BuildControlScript(_settings.PlaybackMode));

        // 녹화 가능 여부(DRM/보호/캡처 미지원) 자동 판별 스크립트 주입.
        await Core.AddScriptToExecuteOnDocumentCreatedAsync(RecordabilityScript);

        // 본편 영상의 재생/일시정지 상태 보고(작업 표시줄 미디어 버튼 토글용) 스크립트 주입.
        await Core.AddScriptToExecuteOnDocumentCreatedAsync(PlaybackStateScript);

        ApplyWebContentTheme(_isDark);
        Core.Navigate(initialUrl);
    }

    /// <summary>
    /// 링크 위 컨텍스트 메뉴에 "Open link in new tab"을 "Open link in new window" 바로 위에 추가한다.
    /// 선택하면 MyTube의 새 탭으로 연다.
    /// </summary>
    private void CoreWebView2_ContextMenuRequested(object? sender, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        AddTranslateMenuItem(e);

        CoreWebView2ContextMenuTarget target = e.ContextMenuTarget;
        if (!target.HasLinkUri || string.IsNullOrEmpty(target.LinkUri) || Core is null)
        {
            return;
        }

        string uri = target.LinkUri;
        IList<CoreWebView2ContextMenuItem> items = e.MenuItems;

        int index = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Name == "openLinkInNewWindow")
            {
                index = i;
                break;
            }
        }

        // 메뉴 선택 콜백은 웹 이벤트 처리 중이므로, UI 작업(탭/창 생성)은 메시지 루프로 미룬다.
        CoreWebView2ContextMenuItem newTab = Core.Environment.CreateContextMenuItem(
            "Open link in new tab", null, CoreWebView2ContextMenuItemKind.Command);
        newTab.CustomItemSelected += (_, _) => BeginInvoke(() => OpenInNewTabRequested?.Invoke(this, uri));

        if (index < 0)
        {
            items.Insert(0, newTab);
            return;
        }

        // 기본 "Open link in new window"(WebView2 팝업 창)를 같은 이름의 항목으로 바꿔 MyTube 새 창으로 연다.
        string label = items[index].Label;
        CoreWebView2ContextMenuItem newWindow = Core.Environment.CreateContextMenuItem(
            string.IsNullOrEmpty(label) ? "Open link in new window" : label, null, CoreWebView2ContextMenuItemKind.Command);
        newWindow.CustomItemSelected += (_, _) => BeginInvoke(() => OpenInNewWindowRequested?.Invoke(this, uri));

        items.RemoveAt(index);
        items.Insert(index, newWindow);
        items.Insert(index, newTab);
    }

    // ===== 선택 텍스트 번역 (Claude) =====

    /// <summary>선택 영역을 문단·조각으로 나누고 번역문을 적용하는 페이지 스크립트(SelectionTranslate.js).</summary>
    private static readonly Lazy<string> SelectionTranslateScript = new(() =>
    {
        using Stream stream = typeof(BrowserTab).Assembly.GetManifestResourceStream("MyTube.SelectionTranslate.js")!;
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    });

    private static readonly JsonSerializerOptions ScriptJsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record SelectionCapture(string Id, string Kind, List<ClaudeTranslator.Segment> Segments);

    // 한 번의 호출에 담는 양과 동시 호출 수. 나눠 보내면 끝난 문단부터 화면에 반영된다.
    private const int BatchMaxChars = 3000;
    private const int BatchMaxSegments = 30;
    private const int MaxParallelBatches = 3;

    private bool _translating;

    /// <summary>텍스트를 선택한 상태의 우클릭 메뉴 맨 위에 "Translate to Korean"을 넣는다.</summary>
    private void AddTranslateMenuItem(CoreWebView2ContextMenuRequestedEventArgs e)
    {
        CoreWebView2ContextMenuTarget target = e.ContextMenuTarget;
        if (Core is null || !target.HasSelection || string.IsNullOrWhiteSpace(target.SelectionText))
        {
            return;
        }

        string text = target.SelectionText;
        CoreWebView2ContextMenuItem translate = Core.Environment.CreateContextMenuItem(
            "Translate to Korean", null, CoreWebView2ContextMenuItemKind.Command);
        translate.IsEnabled = !_translating;
        translate.CustomItemSelected += (_, _) => BeginInvoke(() => _ = TranslateSelectionAsync(text));

        e.MenuItems.Insert(0, translate);
        e.MenuItems.Insert(1, Core.Environment.CreateContextMenuItem(
            string.Empty, null, CoreWebView2ContextMenuItemKind.Separator));
    }

    /// <summary>선택한 텍스트를 Claude로 한국어 번역해 그 자리를 번역문으로 바꾼다.</summary>
    private async Task TranslateSelectionAsync(string text)
    {
        if (Core is null || _translating)
        {
            return;
        }

        if (!ClaudeConfig.HasApiKey)
        {
            MessageBox.Show(FindForm(),
                "Claude API 키가 설정되지 않았습니다.\n도구 > 설정 > Claude 연동에서 키를 입력하세요.",
                "Translate to Korean", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _translating = true;
        SelectionCapture? capture = null;
        try
        {
            string json = await Core.ExecuteScriptAsync(SelectionTranslateScript.Value + "\n__myTubeTr.capture();");
            capture = JsonSerializer.Deserialize<SelectionCapture>(json, ScriptJsonOptions);

            if (capture is { Kind: "blocks" })
            {
                await TranslateBlocksAsync(capture);
                return;
            }

            // 입력창은 일반 텍스트라 통째로 번역한다.
            string translated = await ClaudeTranslator.TranslateToKoreanAsync(text);
            bool replaced = capture is { Kind: "input" }
                && await RunTranslateScriptAsync($"applyInput({ToJs(capture.Id)}, {ToJs(translated)})") == "true";

            // iframe 안 선택 등 영역을 바꿀 수 없으면 번역문을 보여준다.
            if (!replaced && !IsDisposed)
            {
                ShowTranslateMessage(translated, MessageBoxIcon.None);
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                ShowTranslateMessage("번역하지 못했습니다.\n\n" + ex.Message, MessageBoxIcon.Error);
            }
        }
        finally
        {
            _translating = false;
            if (capture is { Id.Length: > 0 })
            {
                await RunTranslateScriptAsync($"finish({ToJs(capture.Id)})");
            }
        }
    }

    /// <summary>문단들을 묶음으로 나눠 번역하고, 끝나는 묶음부터 텍스트만 바꾼다(링크·서식은 유지).</summary>
    private async Task TranslateBlocksAsync(SelectionCapture capture)
    {
        if (capture.Segments.Count == 0)
        {
            ShowTranslateMessage("선택한 영역에 번역할 외국어 문장이 없습니다.", MessageBoxIcon.Information);
            return;
        }

        int applied = 0;
        Exception? error = null;
        using SemaphoreSlim gate = new(MaxParallelBatches);

        async Task RunBatchAsync(List<ClaudeTranslator.Segment> batch)
        {
            await gate.WaitAsync();
            try
            {
                // 앞선 묶음이 실패했거나(키 오류 등) 탭이 닫혔으면 더 호출하지 않는다.
                if (error is not null || IsDisposed)
                {
                    return;
                }

                List<ClaudeTranslator.Segment> translated = await ClaudeTranslator.TranslateSegmentsAsync(batch);
                var results = translated.Select(s => new { s.Id, Runs = s.Runs.Select(r => r.Text) });
                string count = await RunTranslateScriptAsync($"apply({ToJs(capture.Id)}, {ToJs(results)})");
                applied += int.TryParse(count, out int n) ? n : 0;
            }
            catch (Exception ex)
            {
                error ??= ex;
            }
            finally
            {
                gate.Release();
            }
        }

        await Task.WhenAll(SplitIntoBatches(capture.Segments).Select(RunBatchAsync).ToList());

        int missed = capture.Segments.Count - applied;
        if (missed == 0 || IsDisposed)
        {
            return;
        }

        string message = $"문단 {capture.Segments.Count}개 중 {missed}개를 바꾸지 못했습니다(원문 유지).\n\n"
            + (error?.Message ?? "번역하는 동안 페이지가 바뀌었거나 번역 결과가 원문 구조와 맞지 않았습니다.");
        ShowTranslateMessage(message, error is null ? MessageBoxIcon.Warning : MessageBoxIcon.Error);
    }

    private static List<List<ClaudeTranslator.Segment>> SplitIntoBatches(List<ClaudeTranslator.Segment> segments)
    {
        List<List<ClaudeTranslator.Segment>> batches = new();
        int chars = 0;
        foreach (ClaudeTranslator.Segment segment in segments)
        {
            int length = segment.Runs.Sum(r => r.Text.Length);
            if (batches.Count == 0 || batches[^1].Count >= BatchMaxSegments || chars + length > BatchMaxChars)
            {
                batches.Add(new());
                chars = 0;
            }

            batches[^1].Add(segment);
            chars += length;
        }

        return batches;
    }

    private static string ToJs<T>(T value) => JsonSerializer.Serialize(value, ScriptJsonOptions);

    /// <summary>__myTubeTr의 함수를 호출한다. 페이지 이동이나 탭 닫힘으로 실패하면 "null".</summary>
    private async Task<string> RunTranslateScriptAsync(string call)
    {
        try
        {
            return IsDisposed || Core is null
                ? "null"
                : await Core.ExecuteScriptAsync($"window.__myTubeTr ? __myTubeTr.{call} : null");
        }
        catch (Exception)
        {
            return "null";
        }
    }

    private void ShowTranslateMessage(string message, MessageBoxIcon icon) =>
        MessageBox.Show(FindForm(), message, "Translate to Korean", MessageBoxButtons.OK, icon);

    /// <summary>
    /// 페이지에 'f' 키 입력을 보내 'f' 키를 누른 것과 같은 효과(앱 + 플레이어 전체 화면 토글)를 낸다.
    /// DevTools 입력 이벤트는 실제 사용자 입력으로 취급되어 플레이어 전체 화면 진입도 허용된다.
    /// </summary>
    public async Task PressFullScreenKeyAsync()
    {
        if (Core is null)
        {
            return;
        }

        try
        {
            // 입력창에 포커스가 있으면 'f'가 입력되어 버리므로 먼저 포커스를 뺀다.
            await Core.ExecuteScriptAsync(
                "(function(){var el=document.activeElement;if(!el)return;var t=(el.tagName||'').toUpperCase();" +
                "if(t==='INPUT'||t==='TEXTAREA'||t==='SELECT'||el.isContentEditable)el.blur();})();");
            await Core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",
                """{"type":"keyDown","key":"f","code":"KeyF","text":"f","unmodifiedText":"f","windowsVirtualKeyCode":70,"nativeVirtualKeyCode":70}""");
            await Core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",
                """{"type":"keyUp","key":"f","code":"KeyF","windowsVirtualKeyCode":70,"nativeVirtualKeyCode":70}""");
        }
        catch (Exception)
        {
            // 탭이 닫히는 중 등: 무시
        }
    }

    /// <summary>플레이어(문서) 전체 화면을 해제한다. 해제에는 사용자 활성화가 필요 없다.</summary>
    public async Task ExitPlayerFullScreenAsync()
    {
        if (Core is null)
        {
            return;
        }

        try
        {
            await Core.ExecuteScriptAsync("if (document.fullscreenElement) document.exitFullscreen();");
        }
        catch (Exception)
        {
            // 탭이 닫히는 중 등: 무시
        }
    }

    /// <summary>
    /// 재생 모드를 적용한다. 현재 문서에 즉시 반영하고, 이후 전체 로드되는 문서를 위해
    /// 주입 스크립트도 갱신한다.
    /// </summary>
    public async Task SetPlaybackModeAsync(PlaybackMode mode)
    {
        if (Core is null)
        {
            return;
        }

        await Core.ExecuteScriptAsync("window.__myTubePlayMode=" + (int)mode + ";");

        if (_controlScriptId is not null)
        {
            Core.RemoveScriptToExecuteOnDocumentCreated(_controlScriptId);
        }

        _controlScriptId = await Core.AddScriptToExecuteOnDocumentCreatedAsync(BuildControlScript(mode));
    }

    // 재생 모드: 0 = 유튜브 방식(간섭 없음), 1 = 단일 재생(끝 직전 정지), 2 = 단일 연속 재생(끝 직전 0초로 되감아 재생)
    private static string BuildControlScript(PlaybackMode mode) => """
        (function () {
            window.__myTubePlayMode = __MODE__;
            if (window.__myTubeCtl) return;
            window.__myTubeCtl = true;

            var EPS = 0.5; // 끝나기 이만큼 전(초)에 개입

            function mainVideo() {
                return document.querySelector('video.html5-main-video') || document.querySelector('video');
            }
            function stopRecordingFor(v) {
                try {
                    if (window.__myTubeRec
                        && (window.__myTubeRec.state === 'recording' || window.__myTubeRec.state === 'paused')
                        && (!window.__myTubeRecVideo || v === window.__myTubeRecVideo)) {
                        window.__myTubeRec.stop();
                    }
                } catch (ex) {}
            }

            // 유튜브 방식: 자연스러운 ended에서 녹화만 저장(그 뒤 YouTube가 알아서 진행).
            // 그 외 모드: 혹시 개입을 놓쳐 ended가 와도 최후의 방어.
            window.addEventListener('ended', function (e) {
                var v = e.target;
                if (!v || v.tagName !== 'VIDEO') return;
                stopRecordingFor(v);
                if (window.__myTubePlayMode !== 0 && v === mainVideo()) {
                    e.stopImmediatePropagation();
                    if (window.__myTubePlayMode === 2) {
                        try { v.currentTime = 0; v.play(); } catch (ex) {}
                    }
                }
            }, true);

            // 유튜브 방식(0)이 아니면 끝나기 직전에 개입:
            //   단일 재생(1) → 일시정지,  단일 연속 재생(2) → 0초로 되감아 재생.
            window.addEventListener('timeupdate', function (e) {
                if (window.__myTubePlayMode === 0) return;
                var v = e.target;
                if (!v || v.tagName !== 'VIDEO' || v !== mainVideo()) return;
                var d = v.duration;
                if (!isFinite(d) || d <= 0) return;
                if (d - v.currentTime <= 1.0 && !v.__myTubeGuarding) {
                    v.__myTubeGuarding = true;
                    (function guard() {
                        var mode = window.__myTubePlayMode;
                        if (mode === 0) { v.__myTubeGuarding = false; return; }
                        if (v.paused || v.ended) { v.__myTubeGuarding = false; return; }
                        var dd = v.duration;
                        if (isFinite(dd) && dd > 0) {
                            if (v.currentTime >= dd - EPS) {
                                stopRecordingFor(v);
                                if (mode === 2) {
                                    try { v.currentTime = 0; } catch (ex) {}
                                    try { v.play(); } catch (ex) {}
                                } else {
                                    try { v.pause(); } catch (ex) {}
                                }
                                v.__myTubeGuarding = false;
                                return;
                            }
                            if (dd - v.currentTime > 1.2) { v.__myTubeGuarding = false; return; }
                        }
                        requestAnimationFrame(guard);
                    })();
                }
            }, true);
        })();
        """.Replace("__MODE__", ((int)mode).ToString());

    public void NavigateTo(string url) => Core?.Navigate(url);

    public void Reload() => Core?.Reload();

    public void GoBack()
    {
        if (Core is { CanGoBack: true })
        {
            Core.GoBack();
        }
    }

    public void GoForward()
    {
        if (Core is { CanGoForward: true })
        {
            Core.GoForward();
        }
    }

    public void ToggleRecord() => recordButton.PerformClick();

    /// <summary>본편 영상의 재생/일시정지를 토글한다(작업 표시줄 버튼용).</summary>
    public async Task TogglePlayPauseAsync()
    {
        if (Core is null)
        {
            return;
        }

        try
        {
            await Core.ExecuteScriptAsync(
                "(function(){var v=document.querySelector('video.html5-main-video')||document.querySelector('video');" +
                "if(v){try{v.paused?v.play():v.pause();}catch(e){}}})();");
        }
        catch (Exception)
        {
            // 탭이 닫히는 중 등: 무시
        }
    }

    /// <summary>다음 영상으로 이동한다(플레이어의 '다음' 버튼, 없으면 Shift+N).</summary>
    public Task PlayNextAsync() => ClickPlayerButtonAsync(".ytp-next-button", "N");

    /// <summary>이전 영상으로 이동한다(플레이어의 '이전' 버튼, 없으면 Shift+P).</summary>
    public Task PlayPreviousAsync() => ClickPlayerButtonAsync(".ytp-prev-button", "P");

    private async Task ClickPlayerButtonAsync(string selector, string shiftKey)
    {
        if (Core is null)
        {
            return;
        }

        try
        {
            // 1) 플레이어의 이전/다음 버튼이 있으면 클릭.
            string clicked = TrimJsonString(await Core.ExecuteScriptAsync(
                "(function(){var b=document.querySelector('" + selector + "');" +
                "if(b&&b.offsetParent!==null){b.click();return 'ok';}return 'no';})();"));
            if (clicked == "ok")
            {
                return;
            }

            // 2) 폴백: 유튜브 단축키(Shift+N 다음 / Shift+P 이전)를 실제 입력으로 전달.
            string down = """{"type":"keyDown","modifiers":8,"key":"__K__","code":"Key__K__","windowsVirtualKeyCode":__VK__,"nativeVirtualKeyCode":__VK__}"""
                .Replace("__K__", shiftKey).Replace("__VK__", ((int)shiftKey[0]).ToString());
            string up = """{"type":"keyUp","modifiers":8,"key":"__K__","code":"Key__K__","windowsVirtualKeyCode":__VK__,"nativeVirtualKeyCode":__VK__}"""
                .Replace("__K__", shiftKey).Replace("__VK__", ((int)shiftKey[0]).ToString());
            await Core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", down);
            await Core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", up);
        }
        catch (Exception)
        {
            // 탭이 닫히는 중 등: 무시
        }
    }

    public async Task ShowFindBarAsync()
    {
        if (Core is null)
        {
            return;
        }

        CoreWebView2FindOptions options = Core.Environment.CreateFindOptions();
        options.FindTerm = string.Empty;
        options.SuppressDefaultFindDialog = false;
        options.ShouldHighlightAllMatches = true;
        await Core.Find.StartAsync(options);
    }

    public void FocusWeb() => webView.Focus();

    /// <summary>탭 상단의 녹화 도구 모음 표시 여부(전체 화면에서 숨김).</summary>
    public void SetChromeVisible(bool visible) => recordToolStrip.Visible = visible;

    // ===== 테마 =====

    private Color IdleForeColor => _isDark ? DarkPalette.Text : SystemColors.ControlText;

    private Color PhaseColor => _recordPhase switch
    {
        RecordingPhase.Recording => RecordingColor,
        RecordingPhase.Armed => ArmedColor,
        RecordingPhase.Paused => ArmedColor,
        _ => IdleForeColor,
    };

    public void ApplyTheme(bool dark)
    {
        _isDark = dark;

        webView.DefaultBackgroundColor = dark ? DarkPalette.Background : Color.White;

        ToolStripProfessionalRenderer renderer = dark
            ? new ToolStripProfessionalRenderer(new DarkColorTable())
            : new ToolStripProfessionalRenderer();
        recordToolStrip.Renderer = renderer;
        recordToolStrip.BackColor = dark ? DarkPalette.Background : SystemColors.Control;
        recordToolStrip.ForeColor = dark ? DarkPalette.Text : SystemColors.ControlText;
        recordButton.ForeColor = PhaseColor;
        recordStatusLabel.ForeColor = PhaseColor;

        BackColor = dark ? DarkPalette.Background : SystemColors.Control;

        ApplyWebContentTheme(dark);
    }

    private void ApplyWebContentTheme(bool dark)
    {
        if (Core is null)
        {
            return;
        }

        Core.Profile.PreferredColorScheme = dark
            ? CoreWebView2PreferredColorScheme.Dark
            : CoreWebView2PreferredColorScheme.Light;
    }

    // ===== 녹화 (MediaRecorder) =====

    private const string StartRecordingScript = """
        (function () {
            try {
                if (window.__myTubeRec && window.__myTubeRec.state === 'recording') return 'ok';
                if (window.__myTubeArmed) {
                    try { window.__myTubeArmed.cancel(); } catch (e) {}
                    window.__myTubeArmed = null;
                }
                if (!document.querySelector('video')) return 'no-video';

                // 목록의 마우스오버 미리보기(inline preview)는 녹화 대상에서 제외한다.
                function isPreview(v) {
                    try { return !!(v.closest && v.closest('#inline-preview-player, ytd-video-preview, #video-preview')); }
                    catch (e) { return false; }
                }
                function isMain(v) { return v && v.tagName === 'VIDEO' && !isPreview(v); }
                function pickPlayingMain() {
                    var list = Array.prototype.slice.call(document.querySelectorAll('video'));
                    list = list.filter(function (v) { return isMain(v) && !v.paused && !v.ended && v.readyState >= 2; });
                    list.sort(function (a, b) { return (b.videoWidth * b.videoHeight) - (a.videoWidth * a.videoHeight); });
                    return list[0] || null;
                }

                function post(type, extra) {
                    try {
                        var msg = { type: type };
                        if (extra) { for (var k in extra) { msg[k] = extra[k]; } }
                        window.chrome.webview.postMessage(JSON.stringify(msg));
                    } catch (e) {}
                }

                function beginRecording(v) {
                    var capture = v.captureStream || v.mozCaptureStream;
                    if (!capture) { post('recording-error', { reason: 'no-capture' }); return; }
                    var stream = capture.call(v);
                    if (!stream || stream.getVideoTracks().length === 0) { post('recording-error', { reason: 'no-stream' }); return; }
                    var types = ['video/webm;codecs=vp9,opus', 'video/webm;codecs=vp8,opus', 'video/webm'];
                    var mime = types.filter(function (t) { return MediaRecorder.isTypeSupported(t); })[0] || '';
                    var rec = new MediaRecorder(stream, mime ? { mimeType: mime } : undefined);
                    var chunks = [];
                    rec.ondataavailable = function (e) { if (e.data && e.data.size > 0) chunks.push(e.data); };

                    // 영상이 멈추면 녹화도 일시정지, 다시 재생되면 녹화도 이어서 진행.
                    var onVideoPause = function () {
                        try { if (rec.state === 'recording') rec.pause(); } catch (e) {}
                    };
                    var onVideoPlaying = function () {
                        try { if (rec.state === 'paused') rec.resume(); } catch (e) {}
                    };
                    rec.onpause = function () { post('recording-paused'); };
                    rec.onresume = function () { post('recording-resumed'); };
                    v.addEventListener('pause', onVideoPause);
                    v.addEventListener('playing', onVideoPlaying);

                    rec.onstop = function () {
                        v.removeEventListener('pause', onVideoPause);
                        v.removeEventListener('playing', onVideoPlaying);
                        var title = (document.title || 'recording').replace(/\s*-\s*YouTube\s*$/i, '');
                        title = title.replace(/[\\/:*?"<>|]/g, '_').replace(/\s+/g, ' ').trim();
                        if (!title) title = 'recording';
                        post('recording-saving', { title: title });
                        var blob = new Blob(chunks, { type: mime || 'video/webm' });
                        var url = URL.createObjectURL(blob);
                        var a = document.createElement('a');
                        a.href = url;
                        a.download = title + '.webm';
                        document.body.appendChild(a);
                        a.click();
                        setTimeout(function () { URL.revokeObjectURL(url); a.remove(); }, 1000);
                        window.__myTubeRec = null;
                        window.__myTubeRecVideo = null;
                    };
                    // 재생 완료(ended) 자동 중지/저장은 주입된 제어 스크립트가 처리한다.
                    window.__myTubeRec = rec;
                    window.__myTubeRecVideo = v;
                    rec.start();
                    post('recording-started');
                }

                var playing = pickPlayingMain();
                if (playing) {
                    beginRecording(playing);
                    return 'ok';
                }

                // 본편 영상이 재생을 시작할 때까지 대기(목록의 마우스오버 미리보기는 무시).
                var onPlaying = function (e) {
                    var v = e.target;
                    if (!isMain(v)) return;
                    document.removeEventListener('playing', onPlaying, true);
                    window.__myTubeArmed = null;
                    beginRecording(v);
                };
                window.__myTubeArmed = {
                    cancel: function () { document.removeEventListener('playing', onPlaying, true); }
                };
                document.addEventListener('playing', onPlaying, true);
                post('recording-armed');
                return 'ok';
            } catch (err) {
                return 'error:' + (err && err.message ? err.message : err);
            }
        })();
        """;

    private const string StopRecordingScript = """
        (function () {
            try {
                var rec = window.__myTubeRec;
                if (!rec || (rec.state !== 'recording' && rec.state !== 'paused')) return 'not-recording';
                rec.stop();
                return 'stopped';
            } catch (err) {
                return 'error:' + (err && err.message ? err.message : err);
            }
        })();
        """;

    private const string CancelArmScript = """
        (function () {
            try {
                if (window.__myTubeArmed) {
                    try { window.__myTubeArmed.cancel(); } catch (e) {}
                    window.__myTubeArmed = null;
                    return 'cancelled';
                }
                return 'not-armed';
            } catch (err) {
                return 'error:' + (err && err.message ? err.message : err);
            }
        })();
        """;

    // 현재 페이지의 '본편' 영상이 녹화 가능한지 주기적으로 판별해 변화가 있을 때만 알린다.
    //   none        : 영상 없음(판단 보류 → 가능으로 처리)
    //   ok          : 녹화 가능
    //   drm         : EME/DRM(Widevine 등) 보호 → 녹화 불가(넷플릭스 등)
    //   protected   : 캔버스 캡처 차단(크로스오리진/보호) → 녹화 불가
    //   no-capture  : captureStream 미지원 → 녹화 불가
    private const string RecordabilityScript = """
        (function () {
            if (window.__myTubeRecDet) return;
            window.__myTubeRecDet = true;
            function mainVideo() {
                return document.querySelector('video.html5-main-video') || document.querySelector('video');
            }
            // 'ok?' = 프레임 미준비로 아직 미확정(가능으로 둠). 나머지는 확정 판정.
            function verdict(v) {
                if (!v) return 'none';
                if (v.mediaKeys) return 'drm';               // EME/DRM 부착됨
                var cap = v.captureStream || v.mozCaptureStream;
                if (!cap) return 'no-capture';
                if (v.readyState < 2 || !v.videoWidth) return 'ok?'; // 판단 보류(캔버스 검사 생략)
                try {
                    var c = document.createElement('canvas');
                    c.width = 16; c.height = 16;
                    var ctx = c.getContext('2d', { willReadFrequently: true });
                    ctx.drawImage(v, 0, 0, 16, 16);
                    ctx.getImageData(0, 0, 16, 16); // 보호/tainted면 SecurityError
                    return 'ok';
                } catch (e) {
                    return 'protected';
                }
            }

            var last = null;      // 마지막으로 통지한 판정
            var settled = false;  // 현재 영상 컨텍스트에 대해 확정됐는지(확정되면 비싼 검사 중단)
            var ctxVideo = null;  // 추적 중인 video 요소
            var ctxSrc = '';      // 그 video의 소스
            var ctxHref = '';     // 그때의 location.href

            function post(vd) {
                try { window.chrome.webview.postMessage(JSON.stringify({ type: 'recordability', verdict: vd })); } catch (e) {}
            }

            function tick() {
                var v = mainVideo();
                var src = v ? (v.currentSrc || v.src || '') : '';
                var href = location.href;

                // 영상 요소/소스/주소(SPA 전환)가 바뀌면 다시 판별한다.
                if (v !== ctxVideo || src !== ctxSrc || href !== ctxHref) {
                    ctxVideo = v; ctxSrc = src; ctxHref = href;
                    settled = false;
                }

                // 확정된 뒤에는 경량 컨텍스트 확인만 하고 비싼 캔버스 검사는 건너뛴다.
                if (settled) return;

                var vd = verdict(v);
                var pending = vd === 'ok?';          // 프레임 대기 중(미확정)
                var report = pending ? 'ok' : vd;    // 통지는 'ok'로(C# 쪽은 ok/none/미지정을 가능으로 처리)

                if (report !== last) {
                    last = report;
                    post(report);
                }

                // 확정 판정(ok/drm/protected/no-capture)이면 컨텍스트가 바뀌기 전까지 멈춘다.
                // 'none'(영상 없음)·'ok?'(프레임 대기)는 계속 지켜본다(캔버스 검사는 안 함).
                if (!pending && vd !== 'none') {
                    settled = true;
                }
            }

            setInterval(tick, 1000);
            tick();
        })();
        """;

    // 본편 영상(목록 미리보기 제외)의 재생/일시정지를 감지해 상태 변화 시 알린다.
    private const string PlaybackStateScript = """
        (function () {
            if (window.__myTubePbState) return;
            window.__myTubePbState = true;
            function isPreview(v) {
                try { return !!(v.closest && v.closest('#inline-preview-player, ytd-video-preview, #video-preview')); }
                catch (e) { return false; }
            }
            function isMain(v) { return v && v.tagName === 'VIDEO' && !isPreview(v); }
            function post(playing) {
                try { window.chrome.webview.postMessage(JSON.stringify({ type: 'playback-state', playing: playing })); } catch (e) {}
            }
            document.addEventListener('play', function (e) { if (isMain(e.target)) post(true); }, true);
            document.addEventListener('pause', function (e) { if (isMain(e.target)) post(false); }, true);
        })();
        """;

    private const string ShortcutScript = """
        (function () {
            if (window.__myTubeKeys) return;
            window.__myTubeKeys = true;
            function send(type) {
                try { window.chrome.webview.postMessage(JSON.stringify({ type: type })); } catch (ex) {}
            }
            function isTyping() {
                var el = document.activeElement;
                if (!el) return false;
                var tag = (el.tagName || '').toUpperCase();
                return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || el.isContentEditable;
            }
            window.addEventListener('keydown', function (e) {
                var k = e.key;
                var onlyCtrl = e.ctrlKey && !e.shiftKey && !e.altKey && !e.metaKey;
                var onlyAlt = e.altKey && !e.ctrlKey && !e.shiftKey && !e.metaKey;
                var noMod = !e.ctrlKey && !e.shiftKey && !e.altKey && !e.metaKey;

                // 'f'(수식키 없음, 입력 중 아님): 앱 전체 화면 토글.
                // preventDefault 하지 않으므로 유튜브 기본 동작('f' = 플레이어 전체 화면)도 함께 적용된다.
                if (noMod && (k === 'f' || k === 'F' || e.keyCode === 70) && !isTyping()) {
                    send('toggle-fullscreen');
                    return;
                }

                // ESC(수식키 없음, 입력 중 아님): 'f'와 동일하게 앱 전체 화면을 해제한다.
                // 플레이어 전체 화면은 브라우저 기본 동작으로 함께 해제된다.
                // (브라우저 규칙상 ESC는 사용자 활성화로 인정되지 않아 전체 화면 '진입'은 불가하므로 해제만 한다.)
                if (noMod && (k === 'Escape' || k === 'Esc' || e.keyCode === 27) && !isTyping()) {
                    send('exit-fullscreen');
                    return;
                }

                var type = null;
                if (onlyCtrl && (k === 'r' || k === 'R' || e.keyCode === 82)) type = 'shortcut-record';
                else if (onlyCtrl && (k === 'f' || k === 'F' || e.keyCode === 70)) type = 'find';
                else if (noMod && (k === 'F5' || e.keyCode === 116)) type = 'nav-reload';
                else if (onlyAlt && (k === 'ArrowLeft' || e.keyCode === 37)) type = 'nav-back';
                else if (onlyAlt && (k === 'ArrowRight' || e.keyCode === 39)) type = 'nav-forward';
                else if (onlyCtrl && (k === 'w' || k === 'W' || e.keyCode === 87)) type = 'close-tab';
                else if (onlyCtrl && (k === 'F4' || e.keyCode === 115)) type = 'close-tab';
                else if (onlyCtrl && (k === 't' || k === 'T' || e.keyCode === 84)) type = 'new-tab';
                else if (onlyCtrl && (k === 'n' || k === 'N' || e.keyCode === 78)) type = 'new-window';
                else if (onlyCtrl && (k === 'PageUp' || e.keyCode === 33)) type = 'prev-tab';
                else if (onlyCtrl && (k === 'PageDown' || e.keyCode === 34)) type = 'next-tab';
                if (type) {
                    e.preventDefault();
                    e.stopPropagation();
                    send(type);
                }
            }, true);

            // 플레이어 전체 화면 중 ESC는 브라우저가 먼저 소비해 keydown이 오지 않을 수 있다.
            // 플레이어 전체 화면이 해제되면 앱 전체 화면도 함께 해제해 'f'와 같은 결과를 보장한다.
            document.addEventListener('fullscreenchange', function () {
                if (!document.fullscreenElement) send('exit-fullscreen');
            });
        })();
        """;

    private async void RecordButton_Click(object? sender, EventArgs e)
    {
        if (Core is null)
        {
            return;
        }

        // 녹화 불가로 판별된 경우 시작을 막고 사유를 안내(Ctrl+R 등으로 들어온 경우 대비).
        if (_recordPhase == RecordingPhase.Idle && !_recordable)
        {
            ShowInfo("이 콘텐츠는 녹화할 수 없습니다.\n" + (_unrecordableHint ?? string.Empty));
            return;
        }

        switch (_recordPhase)
        {
            case RecordingPhase.Idle:
                await ArmOrStartRecordingAsync();
                break;
            case RecordingPhase.Armed:
                await CancelArmAsync();
                break;
            case RecordingPhase.Recording:
            case RecordingPhase.Paused:
                // 일시정지 중이어도 '중지'를 누르면 녹화를 종료·저장한다.
                await StopRecordingAsync();
                break;
        }
    }

    private async Task ArmOrStartRecordingAsync()
    {
        string result = TrimJsonString(await Core!.ExecuteScriptAsync(StartRecordingScript));
        switch (result)
        {
            case "ok":
                break;
            case "no-video":
                ShowInfo("동영상을 찾을 수 없습니다. 동영상 페이지에서 다시 시도하세요.");
                break;
            default:
                ShowInfo("녹화를 시작할 수 없습니다.\n" + result);
                break;
        }
    }

    private async Task CancelArmAsync()
    {
        await Core!.ExecuteScriptAsync(CancelArmScript);
        SetRecordingPhase(RecordingPhase.Idle);
    }

    private async Task StopRecordingAsync()
    {
        await Core!.ExecuteScriptAsync(StopRecordingScript);
        SetRecordingPhase(RecordingPhase.Idle);
    }

    private void SetRecordingPhase(RecordingPhase phase)
    {
        RecordingPhase prev = _recordPhase;
        _recordPhase = phase;

        switch (phase)
        {
            case RecordingPhase.Idle:
                _recordTimer.Stop();
                _recordAccrued = TimeSpan.Zero;
                recordButton.Text = "● 녹화";
                recordStatusLabel.Text = string.Empty;
                break;
            case RecordingPhase.Armed:
                _recordTimer.Stop();
                _recordAccrued = TimeSpan.Zero;
                recordButton.Enabled = true;
                recordButton.Text = "○ 대기 취소";
                recordStatusLabel.Text = "재생 대기 중...";
                break;
            case RecordingPhase.Recording:
                // Paused에서 복귀면 누적시간 유지, 새로 시작이면 0부터.
                if (prev != RecordingPhase.Paused)
                {
                    _recordAccrued = TimeSpan.Zero;
                }

                _recordStart = DateTime.Now;
                recordButton.Text = "■ 중지";
                UpdateElapsedLabel();
                _recordTimer.Start();
                break;
            case RecordingPhase.Paused:
                // 현재 재생 구간까지의 시간을 누적하고 타이머 정지.
                if (prev == RecordingPhase.Recording)
                {
                    _recordAccrued += DateTime.Now - _recordStart;
                }

                _recordTimer.Stop();
                recordButton.Text = "■ 중지";
                UpdateElapsedLabel();
                break;
        }

        recordButton.ForeColor = PhaseColor;
        recordStatusLabel.ForeColor = PhaseColor;

        // 대기 상태로 돌아오면 녹화 가능 여부(비활성/안내)를 다시 반영한다.
        if (phase == RecordingPhase.Idle)
        {
            ApplyRecordabilityToIdleUi();
        }

        // 비활성 탭 유지 여부가 바뀔 수 있으므로 알린다.
        RecordingPhaseChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>자동 판별 결과를 받아 녹화 가능 여부 상태를 갱신한다.</summary>
    private void UpdateRecordability(string? verdict)
    {
        switch (verdict)
        {
            case "drm":
                _recordable = false;
                _unrecordableHint = "DRM 보호 콘텐츠라 녹화할 수 없습니다.";
                break;
            case "protected":
                _recordable = false;
                _unrecordableHint = "보호된 영상이라 녹화할 수 없습니다.";
                break;
            case "no-capture":
                _recordable = false;
                _unrecordableHint = "이 영상은 캡처를 지원하지 않습니다.";
                break;
            default: // ok, none, 알 수 없음 → 가능으로 처리
                _recordable = true;
                _unrecordableHint = null;
                break;
        }

        // 녹화/대기 중에는 UI를 건드리지 않고, 대기(Idle) 상태에서만 반영.
        if (_recordPhase == RecordingPhase.Idle)
        {
            ApplyRecordabilityToIdleUi();
        }
    }

    /// <summary>대기(Idle) 상태에서 녹화 가능 여부를 버튼/상태 표시에 반영한다.</summary>
    private void ApplyRecordabilityToIdleUi()
    {
        recordButton.Enabled = _recordable;
        recordButton.Text = "● 녹화";
        recordButton.ToolTipText = _recordable
            ? "재생 중인 동영상 녹화 시작/중지 (Ctrl+R)"
            : _unrecordableHint;

        recordStatusLabel.Text = _recordable ? string.Empty : ("⚠ " + _unrecordableHint);
        recordStatusLabel.ForeColor = _recordable ? IdleForeColor : ArmedColor;
        recordButton.ForeColor = _recordable ? IdleForeColor : ArmedColor;
    }

    private void RecordTimer_Tick(object? sender, EventArgs e) => UpdateElapsedLabel();

    private void UpdateElapsedLabel()
    {
        TimeSpan elapsed = _recordAccrued;
        if (_recordPhase == RecordingPhase.Recording)
        {
            elapsed += DateTime.Now - _recordStart;
        }

        string time = elapsed.TotalHours >= 1
            ? elapsed.ToString(@"h\:mm\:ss")
            : elapsed.ToString(@"mm\:ss");
        recordStatusLabel.Text = (_recordPhase == RecordingPhase.Paused ? "⏸ 일시정지  " : "● 녹화 중  ") + time;
    }

    private void CoreWebView2_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string message;
        try
        {
            message = e.TryGetWebMessageAsString();
        }
        catch
        {
            return;
        }

        if (string.IsNullOrEmpty(message))
        {
            return;
        }

        try
        {
            using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(message);
            System.Text.Json.JsonElement root = doc.RootElement;
            if (!root.TryGetProperty("type", out System.Text.Json.JsonElement typeElement))
            {
                return;
            }

            switch (typeElement.GetString())
            {
                case "shortcut-record":
                    recordButton.PerformClick();
                    break;
                case "nav-reload":
                    Reload();
                    break;
                case "nav-back":
                    GoBack();
                    break;
                case "nav-forward":
                    GoForward();
                    break;
                case "find":
                    _ = ShowFindBarAsync();
                    break;
                case "close-tab":
                    CloseRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "new-tab":
                    NewTabRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "new-window":
                    NewWindowRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "toggle-fullscreen":
                    FullScreenToggleRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "exit-fullscreen":
                    FullScreenExitRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "prev-tab":
                    PrevTabRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "next-tab":
                    NextTabRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case "recordability":
                    UpdateRecordability(root.TryGetProperty("verdict", out System.Text.Json.JsonElement vd)
                        ? vd.GetString() : null);
                    break;
                case "playback-state":
                    if (root.TryGetProperty("playing", out System.Text.Json.JsonElement pl))
                    {
                        bool playing = pl.ValueKind == System.Text.Json.JsonValueKind.True;
                        if (IsPlaying != playing)
                        {
                            IsPlaying = playing;
                            PlaybackStateChanged?.Invoke(this, playing);
                        }
                    }

                    break;
                case "recording-armed":
                    SetRecordingPhase(RecordingPhase.Armed);
                    break;
                case "recording-started":
                    SetRecordingPhase(RecordingPhase.Recording);
                    break;
                case "recording-paused":
                    if (_recordPhase == RecordingPhase.Recording)
                    {
                        SetRecordingPhase(RecordingPhase.Paused);
                    }

                    break;
                case "recording-resumed":
                    if (_recordPhase == RecordingPhase.Paused)
                    {
                        SetRecordingPhase(RecordingPhase.Recording);
                    }

                    break;
                case "recording-saving":
                    if (_recordPhase != RecordingPhase.Idle)
                    {
                        SetRecordingPhase(RecordingPhase.Idle);
                    }

                    break;
                case "recording-error":
                    string? reason = root.TryGetProperty("reason", out System.Text.Json.JsonElement r)
                        ? r.GetString()
                        : null;
                    SetRecordingPhase(RecordingPhase.Idle);
                    ShowInfo(reason is "no-capture" or "no-stream"
                        ? "이 동영상은 캡처할 수 없습니다. (DRM 보호 등으로 스트림을 가져올 수 없음)"
                        : "녹화 중 오류가 발생했습니다.");
                    break;
            }
        }
        catch
        {
            // JSON이 아니면 무시.
        }
    }

    private void CoreWebView2_DownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        string uri = e.DownloadOperation.Uri;
        string suggested = Path.GetFileName(e.ResultFilePath);

        bool isRecording = uri.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            && suggested.EndsWith(".webm", StringComparison.OrdinalIgnoreCase);
        if (!isRecording)
        {
            return;
        }

        e.Handled = true;

        string baseName = SanitizeFileName(Path.GetFileNameWithoutExtension(suggested));
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = "recording-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
        }

        string fileName = baseName + ".webm";
        string? targetPath;
        string? saveDir = _settings.SaveDirectory;

        if (!string.IsNullOrWhiteSpace(saveDir) && Directory.Exists(saveDir))
        {
            targetPath = MakeUniquePath(Path.Combine(saveDir, fileName));
        }
        else
        {
            using SaveFileDialog dialog = new()
            {
                FileName = fileName,
                Filter = "WebM 동영상 (*.webm)|*.webm|모든 파일 (*.*)|*.*",
                Title = "녹화 저장"
            };

            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
            {
                e.Cancel = true;
                return;
            }

            targetPath = dialog.FileName;
        }

        e.ResultFilePath = targetPath;

        CoreWebView2DownloadOperation download = e.DownloadOperation;
        download.StateChanged += DownloadOperation_StateChanged;
    }

    private static string SanitizeFileName(string name)
    {
        // 1) 이모지/그림문자 제거  2) 중복 단어 제거  3) 파일명 금지문자 치환  4) 공백 정리
        name = RemoveEmoji(name);
        name = RemoveDuplicateWords(name);

        foreach (char c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }

        name = System.Text.RegularExpressions.Regex.Replace(name, @"\s+", " ");
        return name.Trim(' ', '_', '-');
    }

    /// <summary>이모지 및 그림문자(픽토그램) 계열 문자를 제거한다.</summary>
    private static string RemoveEmoji(string s)
    {
        System.Text.StringBuilder sb = new(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            int cp;
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
            {
                cp = char.ConvertToUtf32(s[i], s[i + 1]);
                i++;
            }
            else
            {
                cp = s[i];
            }

            if (!IsEmojiCodePoint(cp))
            {
                sb.Append(char.ConvertFromUtf32(cp));
            }
        }

        return sb.ToString();
    }

    private static bool IsEmojiCodePoint(int cp)
    {
        // 결합/변형 선택자, 키캡, ZWJ
        if (cp == 0x200D || cp == 0x20E3 || (cp >= 0xFE00 && cp <= 0xFE0F))
        {
            return true;
        }

        // 주요 이모지 블록
        if ((cp >= 0x1F000 && cp <= 0x1FAFF) ||   // 이모지/기호/픽토그램 확장
            (cp >= 0x1F1E6 && cp <= 0x1F1FF) ||   // 지역 표시자(국기)
            (cp >= 0x2600 && cp <= 0x27BF) ||     // 기타 기호 + 딩벳
            (cp >= 0x2B00 && cp <= 0x2BFF) ||     // 기타 기호와 화살표
            cp == 0x2122 || cp == 0x2139)         // ™, ℹ
        {
            return true;
        }

        // 그 밖의 '기타 기호'(So) 범주(예: ☀, ★ 등)
        return System.Globalization.CharUnicodeInfo.GetUnicodeCategory(cp)
            == System.Globalization.UnicodeCategory.OtherSymbol;
    }

    /// <summary>공백으로 구분된 중복 단어를 제거한다(첫 등장만 유지, 대소문자 무시).</summary>
    private static string RemoveDuplicateWords(string s)
    {
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        List<string> words = new();
        foreach (string w in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (seen.Add(w))
            {
                words.Add(w);
            }
        }

        return string.Join(' ', words);
    }

    private async void DownloadOperation_StateChanged(object? sender, object e)
    {
        if (sender is not CoreWebView2DownloadOperation download)
        {
            return;
        }

        if (download.State == CoreWebView2DownloadState.Interrupted)
        {
            download.StateChanged -= DownloadOperation_StateChanged;
            return;
        }

        if (download.State != CoreWebView2DownloadState.Completed)
        {
            return;
        }

        download.StateChanged -= DownloadOperation_StateChanged;
        string webmPath = download.ResultFilePath;

        if (_settings.ConvertToMp4)
        {
            await ConvertToMp4Async(webmPath);
        }
        else
        {
            ShowToast("녹화 완료", Path.GetFileName(webmPath));
        }
    }

    private async Task ConvertToMp4Async(string webmPath)
    {
        string mp4Path = MakeUniquePath(Path.ChangeExtension(webmPath, ".mp4"));

        recordStatusLabel.ForeColor = IdleForeColor;
        recordStatusLabel.Text = "MP4 변환 중...";

        try
        {
            await Task.Run(() =>
            {
                Mp4Transcoder.Initialize();
                Mp4Transcoder.Convert(webmPath, mp4Path);
            });

            recordStatusLabel.Text = string.Empty;
            ShowToast("녹화 완료", Path.GetFileName(mp4Path) + "  (MP4 변환됨)");
        }
        catch (DllNotFoundException)
        {
            recordStatusLabel.Text = string.Empty;
            ShowInfo(
                "FFmpeg 네이티브 라이브러리를 찾을 수 없어 MP4로 변환하지 못했습니다. WebM 파일은 저장되어 있습니다.\n\n" +
                webmPath + "\n\n번들된 ffmpeg\\bin 폴더에 FFmpeg 7.x DLL이 있는지 확인하세요.");
        }
        catch (Exception ex)
        {
            recordStatusLabel.Text = string.Empty;
            ShowInfo("MP4 변환 중 오류가 발생했습니다. WebM 파일은 저장되어 있습니다.\n\n" + webmPath + "\n\n" + ex.Message);
        }
    }

    private static string MakeUniquePath(string path)
    {
        if (!File.Exists(path))
        {
            return path;
        }

        string dir = Path.GetDirectoryName(path) ?? string.Empty;
        string name = Path.GetFileNameWithoutExtension(path);
        string ext = Path.GetExtension(path);
        for (int i = 1; ; i++)
        {
            string candidate = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    private static string TrimJsonString(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return string.Empty;
        }

        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<string>(json) ?? string.Empty;
        }
        catch
        {
            return json.Trim('"');
        }
    }

    private void ShowInfo(string message) =>
        MessageBox.Show(FindForm(), message, "녹화", MessageBoxButtons.OK, MessageBoxIcon.Information);

    private void ShowToast(string title, string body) => WindowsToast.Show(title, body);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _recordTimer.Dispose();
            webView.Dispose();
        }

        base.Dispose(disposing);
    }
}
