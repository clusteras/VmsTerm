using VmsTerm.Core.Config;

namespace VmsTerm;

internal sealed class Palette
{
    public Color Foreground { get; }
    public Color BoldForeground { get; }
    public Color Background { get; }
    public Color[] Ansi { get; }

    private Palette(Color fg, Color bold, Color bg)
    {
        Foreground = fg;
        BoldForeground = bold;
        Background = bg;
        Ansi = new[]
        {
            Color.FromArgb(0, 0, 0), Color.FromArgb(205, 49, 49), Color.FromArgb(13, 188, 121),
            Color.FromArgb(229, 229, 16), Color.FromArgb(36, 114, 200), Color.FromArgb(188, 63, 188),
            Color.FromArgb(17, 168, 205), Color.FromArgb(229, 229, 229),
            Color.FromArgb(102, 102, 102), Color.FromArgb(241, 76, 76), Color.FromArgb(35, 209, 139),
            Color.FromArgb(245, 245, 67), Color.FromArgb(59, 142, 234), Color.FromArgb(214, 112, 214),
            Color.FromArgb(41, 184, 219), Color.FromArgb(255, 255, 255),
        };
    }

    public static Palette For(ColorScheme scheme) => scheme switch
    {
        ColorScheme.GreenOnBlack => new Palette(Color.FromArgb(51, 220, 90), Color.FromArgb(140, 255, 160), Color.FromArgb(4, 12, 4)),
        ColorScheme.AmberOnBlack => new Palette(Color.FromArgb(255, 176, 0), Color.FromArgb(255, 214, 110), Color.FromArgb(14, 8, 0)),
        ColorScheme.BlackOnWhite => new Palette(Color.FromArgb(20, 20, 20), Color.Black, Color.FromArgb(250, 250, 246)),
        _ => new Palette(Color.FromArgb(210, 210, 210), Color.White, Color.Black),
    };

    public static string DisplayName(ColorScheme s) => s switch
    {
        ColorScheme.GreenOnBlack => "Grün auf Schwarz",
        ColorScheme.AmberOnBlack => "Bernstein auf Schwarz",
        ColorScheme.BlackOnWhite => "Schwarz auf Weiß",
        _ => "Weiß auf Schwarz",
    };
}
