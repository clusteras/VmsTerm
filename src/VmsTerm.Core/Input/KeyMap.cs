namespace VmsTerm.Core.Input;

public sealed record KeyBinding(string Pc, VtKey Vt);

/// <summary>
/// Zuordnung PC-Tastenkombination → VT-Taste.
/// PC-Tasten werden als Text geführt: "Ctrl+Shift+Alt+Name", z. B. "Alt+F7", "NumPad5", "NumPadEnter".
/// </summary>
public sealed class KeyMap
{
    private readonly Dictionary<string, VtKey> _map = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<KeyBinding> Bindings =>
        _map.Select(kv => new KeyBinding(kv.Key, kv.Value)).OrderBy(b => b.Vt).ThenBy(b => b.Pc);

    public bool TryGet(string pcKey, out VtKey vt) => _map.TryGetValue(pcKey, out vt);

    public IEnumerable<string> KeysFor(VtKey vt) =>
        _map.Where(kv => kv.Value == vt).Select(kv => kv.Key).OrderBy(Sort);

    public void Assign(string pcKey, VtKey vt) => _map[Normalize(pcKey)] = vt;

    public bool Remove(string pcKey) => _map.Remove(Normalize(pcKey));

    public void Clear() => _map.Clear();

    public KeyMap Clone()
    {
        var k = new KeyMap();
        foreach (var kv in _map) k._map[kv.Key] = kv.Value;
        return k;
    }

    public static KeyMap FromBindings(IEnumerable<KeyBinding>? bindings)
    {
        var k = new KeyMap();
        if (bindings is null) return CreateDefault();
        foreach (var b in bindings)
            if (!string.IsNullOrWhiteSpace(b.Pc)) k.Assign(b.Pc, b.Vt);
        return k;
    }

    /// <summary>Standardbelegung für eine deutsche/US-PC-Tastatur.</summary>
    public static KeyMap CreateDefault()
    {
        var k = new KeyMap();
        void A(VtKey vt, params string[] pcs) { foreach (var p in pcs) k.Assign(p, vt); }

        A(VtKey.F6, "F6"); A(VtKey.F7, "F7"); A(VtKey.F8, "F8"); A(VtKey.F9, "F9"); A(VtKey.F10, "F10");
        A(VtKey.F11, "F11"); A(VtKey.F12, "F12");
        A(VtKey.F13, "Alt+F3", "Shift+F3");
        A(VtKey.F14, "Alt+F4", "Shift+F4");
        A(VtKey.Help, "Alt+F5", "Shift+F5");
        A(VtKey.Do, "Alt+F6", "Shift+F6");
        A(VtKey.F17, "Alt+F7", "Shift+F7");
        A(VtKey.F18, "Alt+F8", "Shift+F8");
        A(VtKey.F19, "Alt+F9", "Shift+F9");
        A(VtKey.F20, "Alt+F10", "Shift+F10");

        A(VtKey.Find, "Home");
        A(VtKey.InsertHere, "Insert");
        A(VtKey.Remove, "Delete");
        A(VtKey.Select, "End");
        A(VtKey.PrevScreen, "PageUp");
        A(VtKey.NextScreen, "PageDown");

        A(VtKey.Up, "Up"); A(VtKey.Down, "Down"); A(VtKey.Left, "Left"); A(VtKey.Right, "Right");

        A(VtKey.PF1, "NumLock", "F1");
        A(VtKey.PF2, "NumPadDivide", "F2");
        A(VtKey.PF3, "NumPadMultiply", "F3");
        A(VtKey.PF4, "NumPadSubtract", "F4");
        for (int i = 0; i <= 9; i++) A(VtKey.KP0 + i, "NumPad" + i);
        A(VtKey.KPComma, "NumPadAdd");
        A(VtKey.KPMinus, "Ctrl+NumPadAdd", "Shift+NumPadAdd");
        A(VtKey.KPPeriod, "NumPadDecimal");
        A(VtKey.KPEnter, "NumPadEnter");
        return k;
    }

    /// <summary>Bringt die Modifikatoren in die feste Reihenfolge Ctrl+Shift+Alt.</summary>
    public static string Normalize(string pc)
    {
        var parts = pc.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return pc;
        bool ctrl = false, shift = false, alt = false;
        string key = parts[^1];
        foreach (var p in parts[..^1])
        {
            switch (p.ToLowerInvariant())
            {
                case "ctrl": case "strg": ctrl = true; break;
                case "shift": case "umschalt": shift = true; break;
                case "alt": alt = true; break;
            }
        }
        return Compose(ctrl, shift, alt, key);
    }

    public static string Compose(bool ctrl, bool shift, bool alt, string key) =>
        (ctrl ? "Ctrl+" : "") + (shift ? "Shift+" : "") + (alt ? "Alt+" : "") + key;

    private static string Sort(string s) => (s.Contains('+') ? "1" : "0") + s;
}
