using System.Drawing;
using System.Windows.Forms;

namespace MyTube;

/// <summary>
/// Windows 네이티브 알림. 트레이 NotifyIcon의 풍선 알림을 사용하며
/// Windows 10/11에서는 토스트 알림 및 알림 센터 항목으로 표시된다.
/// </summary>
internal static class WindowsToast
{
    private static NotifyIcon? _icon;

    private static NotifyIcon Icon()
    {
        _icon ??= new NotifyIcon
        {
            Icon = AppIcon.Shared ?? SystemIcons.Application,
            Text = "MyTube",
            Visible = true,
        };
        return _icon;
    }

    /// <summary>토스트 알림을 띄운다(UI 스레드에서 호출).</summary>
    public static void Show(string title, string body)
    {
        try
        {
            NotifyIcon n = Icon();
            n.BalloonTipTitle = title;
            n.BalloonTipText = body;
            n.BalloonTipIcon = ToolTipIcon.Info;
            n.ShowBalloonTip(5000);
        }
        catch
        {
            // 알림 실패는 치명적이지 않으므로 무시.
        }
    }

    /// <summary>앱 종료 시 트레이 아이콘을 정리한다.</summary>
    public static void Dispose()
    {
        if (_icon is not null)
        {
            _icon.Visible = false;
            _icon.Dispose();
            _icon = null;
        }
    }
}
