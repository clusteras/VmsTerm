namespace VmsTerm.Core.Input;

/// <summary>Tasten der VT420/LK401-Tastatur, die auf PC-Tasten gelegt werden können.</summary>
public enum VtKey
{
    // Funktionstasten-Reihe
    F6, F7, F8, F9, F10, F11, F12, F13, F14, Help, Do, F17, F18, F19, F20,
    // Editier-Block
    Find, InsertHere, Remove, Select, PrevScreen, NextScreen,
    // Cursortasten
    Up, Down, Left, Right,
    // Ziffernblock
    PF1, PF2, PF3, PF4,
    KP0, KP1, KP2, KP3, KP4, KP5, KP6, KP7, KP8, KP9,
    KPMinus, KPComma, KPPeriod, KPEnter,
}

public static class VtKeyInfo
{
    public static string DisplayName(VtKey k) => k switch
    {
        VtKey.InsertHere => "Insert Here",
        VtKey.PrevScreen => "Prev Screen",
        VtKey.NextScreen => "Next Screen",
        VtKey.Help => "Help (F15)",
        VtKey.Do => "Do (F16)",
        VtKey.Up => "Pfeil hoch",
        VtKey.Down => "Pfeil runter",
        VtKey.Left => "Pfeil links",
        VtKey.Right => "Pfeil rechts",
        VtKey.KP0 => "Keypad 0",
        VtKey.KP1 => "Keypad 1",
        VtKey.KP2 => "Keypad 2",
        VtKey.KP3 => "Keypad 3",
        VtKey.KP4 => "Keypad 4",
        VtKey.KP5 => "Keypad 5",
        VtKey.KP6 => "Keypad 6",
        VtKey.KP7 => "Keypad 7",
        VtKey.KP8 => "Keypad 8",
        VtKey.KP9 => "Keypad 9",
        VtKey.KPMinus => "Keypad -",
        VtKey.KPComma => "Keypad ,",
        VtKey.KPPeriod => "Keypad .",
        VtKey.KPEnter => "Keypad Enter",
        _ => k.ToString(),
    };

    public static string Group(VtKey k) => k switch
    {
        >= VtKey.F6 and <= VtKey.F20 => "Funktionstasten",
        >= VtKey.Find and <= VtKey.NextScreen => "Editierblock",
        >= VtKey.Up and <= VtKey.Right => "Cursortasten",
        _ => "Ziffernblock",
    };
}
