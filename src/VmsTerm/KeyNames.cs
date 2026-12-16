using VmsTerm.Core.Input;

namespace VmsTerm;

/// <summary>Übersetzt Windows-Tastenereignisse in die Textform der Tastenbelegung ("Alt+F7", "NumPad5" …).</summary>
internal static class KeyNames
{
    public const int WM_KEYDOWN = 0x0100;
    public const int WM_KEYUP = 0x0101;
    public const int WM_CHAR = 0x0102;
    public const int WM_SYSKEYDOWN = 0x0104;
    public const int WM_SYSKEYUP = 0x0105;
    public const int WM_SYSCHAR = 0x0106;

    /// <summary>Liefert null für reine Modifikatortasten.</summary>
    public static string? FromMessage(ref Message msg, Keys keyData)
    {
        var code = keyData & Keys.KeyCode;
        // Bit 24 von lParam: erweiterte Taste (Editierblock/Pfeile statt Ziffernblock)
        bool extended = (((long)msg.LParam >> 24) & 1) != 0;
        var name = BaseName(code, extended);
        if (name is null) return null;
        return KeyMap.Compose(
            (keyData & Keys.Control) != 0,
            (keyData & Keys.Shift) != 0,
            (keyData & Keys.Alt) != 0,
            name);
    }

    private static string? BaseName(Keys code, bool ext) => code switch
    {
        Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
            or Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
            or Keys.Menu or Keys.LMenu or Keys.RMenu
            or Keys.LWin or Keys.RWin or Keys.None => null,

        >= Keys.NumPad0 and <= Keys.NumPad9 => "NumPad" + (code - Keys.NumPad0),
        Keys.Decimal => "NumPadDecimal",
        Keys.Divide => "NumPadDivide",
        Keys.Multiply => "NumPadMultiply",
        Keys.Subtract => "NumPadSubtract",
        Keys.Add => "NumPadAdd",
        Keys.Clear => "NumPad5",
        Keys.NumLock => "NumLock",
        Keys.Return => ext ? "NumPadEnter" : "Enter",

        // Ohne Erweiterungs-Bit stammen diese Tasten vom Ziffernblock (NumLock aus)
        Keys.Insert => ext ? "Insert" : "NumPad0",
        Keys.Delete => ext ? "Delete" : "NumPadDecimal",
        Keys.Home => ext ? "Home" : "NumPad7",
        Keys.End => ext ? "End" : "NumPad1",
        Keys.PageUp => ext ? "PageUp" : "NumPad9",
        Keys.PageDown => ext ? "PageDown" : "NumPad3",
        Keys.Up => ext ? "Up" : "NumPad8",
        Keys.Down => ext ? "Down" : "NumPad2",
        Keys.Left => ext ? "Left" : "NumPad4",
        Keys.Right => ext ? "Right" : "NumPad6",

        Keys.Back => "Backspace",
        Keys.Tab => "Tab",
        Keys.Escape => "Escape",
        Keys.Space => "Space",
        >= Keys.D0 and <= Keys.D9 => ((char)('0' + (code - Keys.D0))).ToString(),
        _ => code.ToString(),
    };

    /// <summary>Anzeigeform für Dialoge (deutsche Tastenbezeichnungen).</summary>
    public static string Display(string pc)
    {
        var parts = pc.Split('+');
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = parts[i] switch
            {
                "Ctrl" => "Strg",
                "Shift" => "Umschalt",
                "PageUp" => "Bild↑",
                "PageDown" => "Bild↓",
                "Home" => "Pos1",
                "End" => "Ende",
                "Insert" => "Einfg",
                "Delete" => "Entf",
                "Up" => "↑",
                "Down" => "↓",
                "Left" => "←",
                "Right" => "→",
                "NumLock" => "Num",
                "NumPadDivide" => "Num /",
                "NumPadMultiply" => "Num *",
                "NumPadSubtract" => "Num -",
                "NumPadAdd" => "Num +",
                "NumPadDecimal" => "Num ,",
                "NumPadEnter" => "Num Enter",
                "Backspace" => "Rück",
                "Escape" => "Esc",
                "Space" => "Leertaste",
                var s when s.StartsWith("NumPad") => "Num " + s[6..],
                var s => s,
            };
        }
        return string.Join("+", parts);
    }
}
