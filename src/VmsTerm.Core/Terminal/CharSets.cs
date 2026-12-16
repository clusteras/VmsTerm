namespace VmsTerm.Core.Terminal;

/// <summary>Zeichensätze, die über G0–G3 eingebunden werden können.</summary>
public enum CharSet
{
    Ascii,
    DecSpecialGraphics,
    DecSupplemental,     // DEC Multinational (MCS), obere Hälfte
    IsoLatin1,           // ISO 8859-1 Supplemental (96 Zeichen)
    DecTechnical,
    UnitedKingdom,
    German,
}

public static class CharSets
{
    // DEC Special Graphics 0x5F..0x7E
    private const string SpecialGraphics =
        " " + // 5F blank
        "◆▒␉␌␍␊°±␤␋┘┐┌└┼⎺⎻─⎼⎽├┤┴┬│≤≥π≠£·";

    /// <summary>Bildet ein 7-Bit-Zeichen (0x20..0x7F) über den angegebenen Satz ab.</summary>
    public static char Map94(CharSet set, byte b)
    {
        char c = (char)b;
        switch (set)
        {
            case CharSet.DecSpecialGraphics:
                if (b >= 0x5F && b <= 0x7E)
                {
                    var g = SpecialGraphics[b - 0x5F];
                    return g == ' ' ? ' ' : g;
                }
                return c;
            case CharSet.UnitedKingdom:
                return b == 0x23 ? '£' : c;
            case CharSet.German:
                return b switch
                {
                    0x40 => '§', 0x5B => 'Ä', 0x5C => 'Ö', 0x5D => 'Ü',
                    0x7B => 'ä', 0x7C => 'ö', 0x7D => 'ü', 0x7E => 'ß',
                    _ => c,
                };
            case CharSet.DecSupplemental:
            case CharSet.IsoLatin1:
                return MapUpper(set, (byte)(b | 0x80));
            default:
                return c;
        }
    }

    /// <summary>Bildet ein Zeichen der oberen Hälfte (0xA0..0xFF) ab.</summary>
    public static char MapUpper(CharSet set, byte b)
    {
        switch (set)
        {
            case CharSet.DecSupplemental:
                return b switch
                {
                    0xA8 => '¤',
                    0xD7 => 'Œ',
                    0xDD => 'Ÿ',
                    0xF7 => 'œ',
                    0xFD => 'ÿ',
                    _ => (char)b,
                };
            case CharSet.IsoLatin1:
                return (char)b;
            default:
                // 94er-Satz in GR: über die untere Hälfte abbilden
                return Map94(set, (byte)(b & 0x7F));
        }
    }

    /// <summary>Wandelt ein Zeichen der Tastatur in ein Byte (DEC MCS / Latin-1) um. -1 = nicht darstellbar.</summary>
    public static int EncodeOutgoing(char c)
    {
        if (c < 0x80) return c;
        return c switch
        {
            'Œ' => 0xD7,
            'Ÿ' => 0xDD,
            'œ' => 0xF7,
            'ÿ' => 0xFD,
            '¤' => 0xA8,
            '€' => -1,
            _ when c >= 0xA0 && c <= 0xFF => c,
            _ => -1,
        };
    }

    public static bool TryParseDesignation(string intermediates, byte final, out CharSet set)
    {
        set = CharSet.Ascii;
        bool is96 = intermediates.Length > 0 && intermediates[0] is '-' or '.' or '/';
        string rest = intermediates.Length > 1 ? intermediates[1..] : string.Empty;

        if (is96)
        {
            if (final == (byte)'A') { set = CharSet.IsoLatin1; return true; }
            if (final == (byte)'<') { set = CharSet.DecSupplemental; return true; }
            return false;
        }

        if (rest == "%" && final == (byte)'5') { set = CharSet.DecSupplemental; return true; }
        if (rest.Length > 0) return false;

        switch ((char)final)
        {
            case 'B': set = CharSet.Ascii; return true;
            case '0': set = CharSet.DecSpecialGraphics; return true;
            case '<': set = CharSet.DecSupplemental; return true;
            case '>': set = CharSet.DecTechnical; return true;
            case 'A': set = CharSet.UnitedKingdom; return true;
            case 'K': set = CharSet.German; return true;
            default: return false;
        }
    }
}
