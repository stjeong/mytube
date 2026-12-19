using System.Threading;

namespace MyTube;

/// <summary>
/// 실행 직후 비동기로 한 번, 이후 실행 중에는 1일 간격으로 GitHub 최신 릴리스를 확인한다.
/// 더 새 버전이 있으면 <see cref="NewerVersion"/>에 담고 <see cref="Changed"/>를 UI 스레드에서 올린다.
/// (타이틀바에 "새 버전 있음" 표시용)
/// </summary>
internal static class UpdateChecker
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    private static bool _started;
    private static SynchronizationContext? _ui;

    /// <summary>더 새 버전 문자열("1.0.60")이 있으면 그 값, 없으면 null.</summary>
    public static string? NewerVersion { get; private set; }

    /// <summary><see cref="NewerVersion"/>이 바뀌면 UI 스레드에서 발생한다.</summary>
    public static event Action? Changed;

    /// <summary>백그라운드 확인 루프를 시작한다(최초 1회만, UI 스레드에서 호출).</summary>
    public static void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _ui = SynchronizationContext.Current;
        _ = LoopAsync();
    }

    private static async Task LoopAsync()
    {
        while (true)
        {
            await CheckOnceAsync();

            try
            {
                await Task.Delay(Interval);
            }
            catch
            {
                // 무시하고 계속.
            }
        }
    }

    private static async Task CheckOnceAsync()
    {
        string? newer = await Updater.GetNewerVersionAsync();
        if (newer == NewerVersion)
        {
            return;
        }

        NewerVersion = newer;
        Post(() => Changed?.Invoke());
    }

    private static void Post(Action action)
    {
        if (_ui is not null)
        {
            _ui.Post(_ => action(), null);
        }
        else
        {
            action();
        }
    }
}
