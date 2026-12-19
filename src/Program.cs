namespace MyTube;

internal static class Program
{
    /// <summary>
    /// 애플리케이션의 주 진입점입니다.
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
        // ApplicationConfiguration.Initialize()는 csproj의
        // ApplicationHighDpiMode(PerMonitorV2) 설정을 그대로 적용합니다.
        ApplicationConfiguration.Initialize();

        // DPI 테스트 모드: --dpitest-settings <결과파일>
        if (args.Length > 0 && args[0] == "--dpitest-settings")
        {
            Environment.Exit(DpiTest.RunSettings(args.Length > 1 ? args[1] : null));
            return;
        }

        // "시작 메뉴"에 DeskInfo가 등록돼 있으면 프로세스 시작을 알린다.
        DeskInfoIntegration.OnStartup();

        // ffmpeg 구성 요소가 없으면(배포 패키지에서 제외됨) GitHub에서 내려받고,
        // 압축(.zip) DLL을 전개한 뒤 등록한다.
        FfmpegHelper.EnsureBinaries();
        FfmpegHelper.PrepareBinaries();
        FfmpegHelper.RegisterBinaries();

        // 메인 윈도우가 준비될 때까지 스플래시 표시(메인이 준비되면 스스로 닫는다).
        SplashForm splash = new(AppSettings.Load().DarkTheme);
        splash.Show();
        Application.DoEvents(); // 메시지 루프 시작 전 한 번 그려두기

        // "Open link in new window"로 MyTube 창이 여러 개일 수 있으므로,
        // 마지막 MyTube 창이 닫힐 때 앱을 끝낸다.
        Application.Run(new MultiWindowContext(new MainForm(splash, restoreSession: true)));

        // 프로세스 종료를 DeskInfo에 알린다(시작 때 등록한 경우).
        DeskInfoIntegration.OnExit();

        // 알림용 트레이 아이콘 정리.
        WindowsToast.Dispose();
    }

    /// <summary>
    /// 주 창이 닫혀도 다른 MyTube 창이 남아 있으면 그 창을 새 주 창으로 삼아 계속 실행한다.
    /// </summary>
    private sealed class MultiWindowContext : ApplicationContext
    {
        public MultiWindowContext(Form main) : base(main)
        {
        }

        protected override void OnMainFormClosed(object? sender, EventArgs e)
        {
            MainForm? next = Application.OpenForms.OfType<MainForm>()
                .FirstOrDefault(f => !ReferenceEquals(f, sender) && !f.IsDisposed);
            if (next is not null)
            {
                MainForm = next;
                return;
            }

            base.OnMainFormClosed(sender, e);
        }
    }
}
