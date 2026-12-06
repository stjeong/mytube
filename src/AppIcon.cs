using System.Drawing;

namespace MyTube;

/// <summary>
/// 앱 아이콘(app.ico, 리소스로 포함)을 로드해 창/작업표시줄 아이콘으로 쓴다.
/// </summary>
internal static class AppIcon
{
    private static readonly Icon? _shared = Load();

    /// <summary>로드된 앱 아이콘(없으면 null).</summary>
    public static Icon? Shared => _shared;

    private static Icon? Load()
    {
        try
        {
            using Stream? s = typeof(AppIcon).Assembly
                .GetManifestResourceStream("MyTube.app.ico");
            return s is null ? null : new Icon(s);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>폼에 앱 아이콘을 적용한다(로드 실패 시 아무 것도 하지 않음).</summary>
    public static void Apply(Form form)
    {
        if (_shared is not null)
        {
            form.Icon = _shared;
        }
    }
}
