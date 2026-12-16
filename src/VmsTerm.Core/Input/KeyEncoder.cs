using VmsTerm.Core.Terminal;

namespace VmsTerm.Core.Input;

/// <summary>Erzeugt die Zeichenfolgen, die eine VT420-Taste an den Host sendet.</summary>
public static class KeyEncoder
{
    private const string CSI = "\u001b[";
    private const string SS3 = "\u001bO";

    public static string Encode(VtKey key, VtTerminal t) =>
        Encode(key, t.CursorKeysApplication, t.KeypadApplication, t.NewLineMode);

    public static string Encode(VtKey key, bool cursorApp, bool keypadApp, bool newLineMode)
    {
        string cursor = cursorApp ? SS3 : CSI;
        return key switch
        {
            VtKey.Up => cursor + "A",
            VtKey.Down => cursor + "B",
            VtKey.Right => cursor + "C",
            VtKey.Left => cursor + "D",

            VtKey.PF1 => SS3 + "P",
            VtKey.PF2 => SS3 + "Q",
            VtKey.PF3 => SS3 + "R",
            VtKey.PF4 => SS3 + "S",

            >= VtKey.KP0 and <= VtKey.KP9 => keypadApp
                ? SS3 + (char)('p' + (key - VtKey.KP0))
                : ((char)('0' + (key - VtKey.KP0))).ToString(),
            VtKey.KPMinus => keypadApp ? SS3 + "m" : "-",
            VtKey.KPComma => keypadApp ? SS3 + "l" : ",",
            VtKey.KPPeriod => keypadApp ? SS3 + "n" : ".",
            VtKey.KPEnter => keypadApp ? SS3 + "M" : (newLineMode ? "\r\n" : "\r"),

            VtKey.Find => CSI + "1~",
            VtKey.InsertHere => CSI + "2~",
            VtKey.Remove => CSI + "3~",
            VtKey.Select => CSI + "4~",
            VtKey.PrevScreen => CSI + "5~",
            VtKey.NextScreen => CSI + "6~",

            VtKey.F6 => CSI + "17~",
            VtKey.F7 => CSI + "18~",
            VtKey.F8 => CSI + "19~",
            VtKey.F9 => CSI + "20~",
            VtKey.F10 => CSI + "21~",
            VtKey.F11 => CSI + "23~",
            VtKey.F12 => CSI + "24~",
            VtKey.F13 => CSI + "25~",
            VtKey.F14 => CSI + "26~",
            VtKey.Help => CSI + "28~",
            VtKey.Do => CSI + "29~",
            VtKey.F17 => CSI + "31~",
            VtKey.F18 => CSI + "32~",
            VtKey.F19 => CSI + "33~",
            VtKey.F20 => CSI + "34~",
            _ => string.Empty,
        };
    }
}
