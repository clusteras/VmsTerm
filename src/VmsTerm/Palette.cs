using VmsTerm.Core.Config;

namespace VmsTerm;

/// <summary>Farben eines Schemas: Vorder- und Hintergrund sowie die 16 ANSI-Farben (0–7 normal, 8–15 hell).</summary>
internal sealed class Palette
{
    public Color Foreground { get; }
    public Color BoldForeground { get; }
    public Color Background { get; }
    public Color[] Ansi { get; }

    private Palette(Color fg, Color bold, Color bg, Color[]? ansi = null)
    {
        Foreground = fg;
        BoldForeground = bold;
        Background = bg;
        Ansi = ansi ?? DefaultAnsi;
    }

    private static readonly Color[] DefaultAnsi = Hex(
        "000000 CD3131 0DBC79 E5E510 2472C8 BC3FBC 11A8CD E5E5E5",
        "666666 F14C4C 23D18B F5F543 3B8EEA D670D6 29B8DB FFFFFF");

    /// <summary>Die Schemata in der Reihenfolge der Auswahlliste.</summary>
    public static IReadOnlyList<ColorScheme> All { get; } = new[]
    {
        ColorScheme.WhiteOnBlack, ColorScheme.GreenOnBlack, ColorScheme.AmberOnBlack, ColorScheme.BlackOnWhite,
        ColorScheme.WhiteOnBlue, ColorScheme.Campbell, ColorScheme.SolarizedDark, ColorScheme.SolarizedLight,
        ColorScheme.Dracula, ColorScheme.Nord, ColorScheme.GruvboxDark, ColorScheme.OneDark,
        ColorScheme.Monokai, ColorScheme.TomorrowNight,
    };

    public static Palette For(ColorScheme scheme) => scheme switch
    {
        ColorScheme.GreenOnBlack => new Palette(C("33DC5A"), C("8CFFA0"), C("040C04")),
        ColorScheme.AmberOnBlack => new Palette(C("FFB000"), C("FFD66E"), C("0E0800")),
        ColorScheme.BlackOnWhite => new Palette(C("141414"), C("000000"), C("FAFAF6"), Hex(
            "000000 C91B00 00A600 A5A000 0225C7 B935B9 00A6B2 7F7F7F",
            "666666 E74343 00C200 8C8A00 3B5BFF D33FD3 008B94 4D4D4D")),
        ColorScheme.WhiteOnBlue => new Palette(C("E8E8E8"), C("FFFFFF"), C("00287A"), Hex(
            "000000 FF6060 50E050 FFFF55 8CB4FF FF7CFF 60E0E0 C0C0C0",
            "808080 FF8A8A 7CFF7C FFFF9A B0CCFF FFA8FF 9AFFFF FFFFFF")),
        // Standard von Windows Terminal
        ColorScheme.Campbell => new Palette(C("CCCCCC"), C("F2F2F2"), C("0C0C0C"), Hex(
            "0C0C0C C50F1F 13A10E C19C00 0037DA 881798 3A96DD CCCCCC",
            "767676 E74856 16C60C F9F1A5 3B78FF B4009E 61D6D6 F2F2F2")),
        ColorScheme.SolarizedDark => new Palette(C("839496"), C("93A1A1"), C("002B36"), Solarized),
        ColorScheme.SolarizedLight => new Palette(C("657B83"), C("586E75"), C("FDF6E3"), Solarized),
        ColorScheme.Dracula => new Palette(C("F8F8F2"), C("FFFFFF"), C("282A36"), Hex(
            "21222C FF5555 50FA7B F1FA8C BD93F9 FF79C6 8BE9FD F8F8F2",
            "6272A4 FF6E6E 69FF94 FFFFA5 D6ACFF FF92DF A4FFFF FFFFFF")),
        ColorScheme.Nord => new Palette(C("D8DEE9"), C("ECEFF4"), C("2E3440"), Hex(
            "3B4252 BF616A A3BE8C EBCB8B 81A1C1 B48EAD 88C0D0 E5E9F0",
            "4C566A BF616A A3BE8C EBCB8B 81A1C1 B48EAD 8FBCBB ECEFF4")),
        ColorScheme.GruvboxDark => new Palette(C("EBDBB2"), C("FBF1C7"), C("282828"), Hex(
            "282828 CC241D 98971A D79921 458588 B16286 689D6A A89984",
            "928374 FB4934 B8BB26 FABD2F 83A598 D3869B 8EC07C EBDBB2")),
        ColorScheme.OneDark => new Palette(C("ABB2BF"), C("D7DAE0"), C("282C34"), Hex(
            "282C34 E06C75 98C379 E5C07B 61AFEF C678DD 56B6C2 ABB2BF",
            "5C6370 E06C75 98C379 E5C07B 61AFEF C678DD 56B6C2 FFFFFF")),
        ColorScheme.Monokai => new Palette(C("F8F8F2"), C("FFFFFF"), C("272822"), Hex(
            "272822 F92672 A6E22E F4BF75 66D9EF AE81FF A1EFE4 F8F8F2",
            "75715E F92672 A6E22E F4BF75 66D9EF AE81FF A1EFE4 F9F8F5")),
        ColorScheme.TomorrowNight => new Palette(C("C5C8C6"), C("EAEAEA"), C("1D1F21"), Hex(
            "1D1F21 CC6666 B5BD68 F0C674 81A2BE B294BB 8ABEB7 C5C8C6",
            "969896 CC6666 B5BD68 F0C674 81A2BE B294BB 8ABEB7 FFFFFF")),
        _ => new Palette(C("D2D2D2"), C("FFFFFF"), C("000000")),
    };

    private static readonly Color[] Solarized = Hex(
        "073642 DC322F 859900 B58900 268BD2 D33682 2AA198 EEE8D5",
        "002B36 CB4B16 586E75 657B83 839496 6C71C4 93A1A1 FDF6E3");

    public static string DisplayName(ColorScheme s) => s switch
    {
        ColorScheme.GreenOnBlack => "Grün auf Schwarz",
        ColorScheme.AmberOnBlack => "Bernstein auf Schwarz",
        ColorScheme.BlackOnWhite => "Schwarz auf Weiß",
        ColorScheme.WhiteOnBlue => "Weiß auf Blau",
        ColorScheme.Campbell => "Campbell (Windows Terminal)",
        ColorScheme.SolarizedDark => "Solarized Dunkel",
        ColorScheme.SolarizedLight => "Solarized Hell",
        ColorScheme.Dracula => "Dracula",
        ColorScheme.Nord => "Nord",
        ColorScheme.GruvboxDark => "Gruvbox Dunkel",
        ColorScheme.OneDark => "One Dark",
        ColorScheme.Monokai => "Monokai",
        ColorScheme.TomorrowNight => "Tomorrow Night",
        _ => "Weiß auf Schwarz",
    };

    private static Color C(string hex) => Color.FromArgb(
        Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex[2..4], 16), Convert.ToInt32(hex[4..6], 16));

    private static Color[] Hex(string normal, string bright) =>
        (normal + " " + bright).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(C).ToArray();
}
