using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MyTube;

/// <summary>
/// 메뉴 항목 중 Tag가 "radio"인 항목은 체크 표시 대신 라디오(●) 아이콘으로 그린다.
/// (선택된 하나에만 ● 가 보이도록)
/// </summary>
internal sealed class RadioMenuRenderer : ToolStripProfessionalRenderer
{
    public RadioMenuRenderer()
    {
    }

    public RadioMenuRenderer(ProfessionalColorTable table) : base(table)
    {
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        if (e.Item is ToolStripMenuItem item && item.Tag as string == "radio")
        {
            if (item.Checked)
            {
                Graphics g = e.Graphics;
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                Rectangle r = e.ImageRectangle;
                int d = Math.Max(6, Math.Min(r.Width, r.Height) - 6);
                int x = r.X + (r.Width - d) / 2;
                int y = r.Y + (r.Height - d) / 2;
                using SolidBrush brush = new(item.ForeColor);
                g.FillEllipse(brush, x, y, d, d);

                g.SmoothingMode = old;
            }

            return; // 라디오 항목은 기본 체크 표시를 그리지 않는다.
        }

        base.OnRenderItemCheck(e);
    }
}

/// <summary>
/// 다크 테마에서 사용할 색상 팔레트.
/// </summary>
internal static class DarkPalette
{
    public static readonly Color Background = Color.FromArgb(32, 32, 32);   // #202020
    public static readonly Color Surface = Color.FromArgb(43, 43, 43);      // 메뉴/드롭다운 배경
    public static readonly Color Hover = Color.FromArgb(62, 62, 64);        // 선택/마우스오버
    public static readonly Color Border = Color.FromArgb(64, 64, 64);
    public static readonly Color Text = Color.FromArgb(240, 240, 240);      // #F0F0F0
}

/// <summary>
/// MenuStrip을 다크로 그리기 위한 ProfessionalColorTable.
/// 기본 렌더러는 BackColor를 그대로 쓰지 않으므로 색상표를 직접 오버라이드한다.
/// </summary>
internal sealed class DarkColorTable : ProfessionalColorTable
{
    public DarkColorTable()
    {
        UseSystemColors = false;
    }

    // 상단 메뉴 바 배경
    public override Color MenuStripGradientBegin => DarkPalette.Background;
    public override Color MenuStripGradientEnd => DarkPalette.Background;

    // 드롭다운(펼쳐진) 메뉴 배경
    public override Color ToolStripDropDownBackground => DarkPalette.Surface;
    public override Color MenuBorder => DarkPalette.Border;

    // 드롭다운 왼쪽 아이콘 여백
    public override Color ImageMarginGradientBegin => DarkPalette.Surface;
    public override Color ImageMarginGradientMiddle => DarkPalette.Surface;
    public override Color ImageMarginGradientEnd => DarkPalette.Surface;

    // 마우스오버/선택된 항목
    public override Color MenuItemSelected => DarkPalette.Hover;
    public override Color MenuItemSelectedGradientBegin => DarkPalette.Hover;
    public override Color MenuItemSelectedGradientEnd => DarkPalette.Hover;
    public override Color MenuItemBorder => DarkPalette.Border;

    // 상단 메뉴 항목을 눌러 펼친 상태
    public override Color MenuItemPressedGradientBegin => DarkPalette.Surface;
    public override Color MenuItemPressedGradientEnd => DarkPalette.Surface;

    // 체크 표시 배경
    public override Color CheckBackground => DarkPalette.Hover;
    public override Color CheckSelectedBackground => DarkPalette.Hover;
    public override Color CheckPressedBackground => DarkPalette.Hover;

    // ToolStrip(주소줄 툴바) 배경/테두리
    public override Color ToolStripGradientBegin => DarkPalette.Background;
    public override Color ToolStripGradientMiddle => DarkPalette.Background;
    public override Color ToolStripGradientEnd => DarkPalette.Background;
    public override Color ToolStripBorder => DarkPalette.Border;

    // ToolStrip 버튼(Go) 마우스오버/누름
    public override Color ButtonSelectedGradientBegin => DarkPalette.Hover;
    public override Color ButtonSelectedGradientMiddle => DarkPalette.Hover;
    public override Color ButtonSelectedGradientEnd => DarkPalette.Hover;
    public override Color ButtonSelectedBorder => DarkPalette.Border;
    public override Color ButtonPressedGradientBegin => DarkPalette.Surface;
    public override Color ButtonPressedGradientMiddle => DarkPalette.Surface;
    public override Color ButtonPressedGradientEnd => DarkPalette.Surface;
    public override Color ButtonPressedBorder => DarkPalette.Border;
}
