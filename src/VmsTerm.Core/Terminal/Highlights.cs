using System.Globalization;

namespace VmsTerm.Core.Terminal;

/// <summary>
/// Farbige Darstellung der VT-Attribute, wie sie viele VMS-Anwendungen für Masken nutzen:
/// fett → eigene Schriftfarbe, invers → eigene Feldfarbe usw. Farben als "#RRGGBB", leer = Attribut wie gewohnt.
/// Gilt nur für Zeichen ohne eigene ANSI-Farbe; was der Host ausdrücklich färbt, bleibt so.
/// </summary>
public sealed class Highlights
{
    public bool Enabled { get; set; }

    /// <summary>Schriftfarbe für fett.</summary>
    public string? Bold { get => _s[0]; set => Set(0, value); }
    /// <summary>Schriftfarbe für unterstrichen.</summary>
    public string? Underline { get => _s[1]; set => Set(1, value); }
    /// <summary>Schriftfarbe für blinkend. Mit Farbe blinkt der Text nicht mehr.</summary>
    public string? Blink { get => _s[2]; set => Set(2, value); }
    /// <summary>Feldfarbe (Hintergrund) für invers.</summary>
    public string? Reverse { get => _s[3]; set => Set(3, value); }
    /// <summary>Feldfarbe für fett und invers zusammen.</summary>
    public string? BoldReverse { get => _s[4]; set => Set(4, value); }
    /// <summary>Farbe des Cursors.</summary>
    public string? Cursor { get => _s[5]; set => Set(5, value); }

    // Texte und daraus gelesene Farben; gelesen wird beim Setzen, nicht bei jeder Zelle.
    private string?[] _s = new string?[6];
    private int?[] _c = new int?[6];

    private void Set(int i, string? v)
    {
        _c[i] = ParseColor(v);
        _s[i] = _c[i] is { } rgb ? FormatColor(rgb) : null;
    }

    /// <summary>Die gelesene Cursorfarbe (0xRRGGBB) oder null.</summary>
    public int? CursorColor => _c[5];

    /// <summary>Die Zuordnung aus typischen VMS-Masken: gelb, grün, helle Felder, blauer Cursor.</summary>
    public static Highlights CreatePreset() => new()
    {
        Enabled = true,
        Bold = "#FFFF40",
        Underline = "#3CD23C",
        Blink = null,
        Reverse = "#F0F0F0",
        BoldReverse = "#FFFF40",
        Cursor = "#2850FF",
    };

    public Highlights Clone()
    {
        var h = (Highlights)MemberwiseClone();
        h._s = (string?[])_s.Clone();
        h._c = (int?[])_c.Clone();
        return h;
    }

    /// <summary>"#RRGGBB" → 0xRRGGBB, sonst null.</summary>
    public static int? ParseColor(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim().TrimStart('#');
        return s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    /// <summary>Kontrastverhältnis nach WCAG (1 bis 21).</summary>
    public static double Contrast(int a, int b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(int rgb)
    {
        static double Ch(int v) { double c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        return 0.2126 * Ch((rgb >> 16) & 255) + 0.7152 * Ch((rgb >> 8) & 255) + 0.0722 * Ch(rgb & 255);
    }

    public static string FormatColor(int rgb) => "#" + (rgb & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);

    /// <summary>
    /// Bestimmt Schrift- und Hintergrundfarbe (0xRRGGBB) einer Zelle mit Standardfarben.
    /// <paramref name="fg"/> und <paramref name="bg"/> kommen mit den Farben des Schemas herein
    /// (fg bereits fett-hell, falls das Schema das vorsieht) und werden angepasst. Invers wird hier aufgelöst.
    /// Liefert true, wenn Blinken durch eine Farbe ersetzt ist.
    /// </summary>
    public bool Apply(CellFlags flags, ref int fg, ref int bg)
    {
        bool bold = (flags & CellFlags.Bold) != 0;
        bool underline = (flags & CellFlags.Underline) != 0;
        bool blink = (flags & CellFlags.Blink) != 0;
        bool reverse = (flags & CellFlags.Reverse) != 0;
        bool blinkAsColor = false;

        if (reverse)
        {
            // Feld: eigene Fläche, Text in der Hintergrundfarbe des Schemas
            int field = (bold ? _c[4] : null) ?? _c[3] ?? fg;
            // Text im Feld: die Farbe des Schemas, die sich besser vom Feld abhebt
            // (bei dunklem Schema meist der Hintergrund, bei hellem die Schrift)
            int text = Contrast(bg, field) >= Contrast(fg, field) ? bg : fg;
            fg = text;
            bg = field;
            return false;
        }
        // Das seltenere Attribut gewinnt: blinkend vor unterstrichen vor fett.
        if (blink && _c[2] is { } bl) { fg = bl; blinkAsColor = true; }
        else if (underline && _c[1] is { } u) fg = u;
        else if (bold && _c[0] is { } b) fg = b;
        return blinkAsColor;
    }
}
