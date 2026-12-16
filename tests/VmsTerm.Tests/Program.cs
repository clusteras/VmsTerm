using System.Text;
using VmsTerm.Core.Config;
using VmsTerm.Core.Input;
using VmsTerm.Core.Net;
using VmsTerm.Core.Terminal;

// Kleiner Test-Runner ohne externe Pakete. Aufruf: dotnet run --project tests/VmsTerm.Tests
var tests = new List<(string Name, Action Body)>();
void Test(string name, Action body) => tests.Add((name, body));

static VtTerminal T(int cols = 80, int rows = 24) => new(cols, rows, 100);
static string Row(VtTerminal t, int r) => t.ScreenLine(r).GetText().TrimEnd();
static void Eq<TV>(TV expected, TV actual, string? what = null)
{
    if (!EqualityComparer<TV>.Default.Equals(expected, actual))
        throw new Exception($"{what ?? "Wert"}: erwartet <{expected}>, erhalten <{actual}>");
}
static List<string> Replies(VtTerminal t)
{
    var list = new List<string>();
    t.Reply += b => list.Add(Encoding.Latin1.GetString(b));
    return list;
}

// ---------------------------------------------------------------- Text & Cursor
Test("Einfacher Text und CRLF", () =>
{
    var t = T();
    t.Feed("Hallo\r\nWelt");
    Eq("Hallo", Row(t, 0)); Eq("Welt", Row(t, 1));
    Eq(1, t.CursorRow); Eq(4, t.CursorCol);
});

Test("CUP und relative Bewegungen", () =>
{
    var t = T();
    t.Feed("\u001b[5;10HX\u001b[2AY\u001b[3DZ\u001b[HQ");
    Eq('X', t.ScreenLine(4).Cells[9].Ch);
    Eq('Y', t.ScreenLine(2).Cells[10].Ch);
    Eq('Z', t.ScreenLine(2).Cells[8].Ch);
    Eq('Q', t.ScreenLine(0).Cells[0].Ch);
});

Test("8-Bit-CSI (0x9B) wird verstanden", () =>
{
    var t = T();
    t.Feed(new byte[] { 0x9B, (byte)'3', (byte)';', (byte)'4', (byte)'H', (byte)'A' });
    Eq('A', t.ScreenLine(2).Cells[3].Ch);
});

Test("Autowrap mit verzögertem Umbruch", () =>
{
    var t = T();
    t.Feed(new string('a', 80));
    Eq(0, t.CursorRow, "Zeile nach 80 Zeichen");
    Eq(79, t.CursorCol);
    t.Feed("\r\nb");
    Eq("b", Row(t, 1), "kein doppelter Zeilenvorschub");
    t.Feed("\u001b[3;1H" + new string('c', 81));
    Eq("c", Row(t, 3));
    Eq(true, t.ScreenLine(2).Wrapped);
});

Test("Ohne Autowrap bleibt der Cursor am Rand", () =>
{
    var t = T();
    t.Feed("\u001b[?7l" + new string('x', 85));
    Eq(0, t.CursorRow);
    Eq(79, t.CursorCol);
});

Test("Tabulatoren", () =>
{
    var t = T();
    t.Feed("a\tb\u001b[3g\u001b[1;5H\u001bH\r\tc");
    Eq('b', t.ScreenLine(0).Cells[8].Ch);
    Eq('c', t.ScreenLine(0).Cells[4].Ch);
});

// ---------------------------------------------------------------- Löschen / Einfügen
Test("ED und EL", () =>
{
    var t = T();
    t.Feed("12345\r\nabcde\u001b[1;3H\u001b[K\u001b[2;3H\u001b[1K");
    Eq("12", Row(t, 0));
    Eq("   de", Row(t, 1));
    t.Feed("\u001b[2J");
    Eq("", Row(t, 0)); Eq("", Row(t, 1));
});

Test("ICH, DCH, ECH, Insert-Modus", () =>
{
    var t = T();
    t.Feed("abcdef\u001b[1;2H\u001b[2@");
    Eq("a  bcdef", Row(t, 0));
    t.Feed("\u001b[3P");
    Eq("acdef", Row(t, 0));
    t.Feed("\u001b[2X");
    Eq("a  ef", Row(t, 0));
    t.Feed("\u001b[4h\u001b[1;1HXY\u001b[4l");
    Eq("XYa  ef", Row(t, 0));
});

Test("IL und DL innerhalb des Scrollbereichs", () =>
{
    var t = T(80, 5);
    t.Feed("1\r\n2\r\n3\r\n4\r\n5\u001b[2;4r\u001b[2;1H\u001b[L");
    Eq("1", Row(t, 0)); Eq("", Row(t, 1)); Eq("2", Row(t, 2)); Eq("3", Row(t, 3)); Eq("5", Row(t, 4));
    t.Feed("\u001b[2;1H\u001b[2M");
    Eq("3", Row(t, 1)); Eq("", Row(t, 2)); Eq("5", Row(t, 4));
});

Test("Scrollbereich (DECSTBM) mit Statuszeile", () =>
{
    var t = T(80, 5);
    t.Feed("\u001b[5;1HSTATUS\u001b[1;4r\u001b[1;1H");
    for (int i = 1; i <= 6; i++) t.Feed($"Z{i}\r\n");
    Eq("STATUS", Row(t, 4), "Statuszeile bleibt stehen");
    Eq("Z6", Row(t, 2));
    Eq(3, t.CursorRow);
});

Test("Scrollback füllt sich beim Scrollen", () =>
{
    var t = T(80, 3);
    for (int i = 1; i <= 5; i++) t.Feed($"L{i}\r\n");
    Eq(3, t.ScrollbackCount);
    Eq("L1", t.GetLine(-3).GetText().TrimEnd());
    Eq("L3", t.GetLine(-1).GetText().TrimEnd());
    Eq("L4", Row(t, 0));
});

Test("Reverse Index am oberen Rand", () =>
{
    var t = T(80, 3);
    t.Feed("a\r\nb\r\nc\u001b[1;1H\u001bM");
    Eq("", Row(t, 0)); Eq("a", Row(t, 1)); Eq("b", Row(t, 2));
});

Test("Origin-Modus", () =>
{
    var t = T();
    t.Feed("\u001b[5;10r\u001b[?6h\u001b[1;1HX\u001b[20;1HY");
    Eq('X', t.ScreenLine(4).Cells[0].Ch);
    Eq('Y', t.ScreenLine(9).Cells[0].Ch, "auf Bereich begrenzt");
});

// ---------------------------------------------------------------- Attribute & Zeichensätze
Test("SGR-Attribute", () =>
{
    var t = T();
    t.Feed("\u001b[1;4;7mA\u001b[0mB\u001b[31;42mC");
    var c = t.ScreenLine(0).Cells;
    Eq(true, c[0].Attr.Has(CellFlags.Bold));
    Eq(true, c[0].Attr.Has(CellFlags.Underline));
    Eq(true, c[0].Attr.Has(CellFlags.Reverse));
    Eq(CellFlags.None, c[1].Attr.Flags);
    Eq((byte)1, c[2].Attr.Fg); Eq((byte)2, c[2].Attr.Bg);
});

Test("DEC-Liniengrafik über SO/SI und ESC ( 0", () =>
{
    var t = T();
    t.Feed("\u001b)0\u000elqk\u000f-\u001b(0x\u001b(B");
    Eq("┌─┐-│", Row(t, 0));
});

Test("DEC MCS und 8-Bit-Zeichen", () =>
{
    var t = T();
    t.Feed(new byte[] { 0xC4, 0xF6, 0xDF, 0xD7 });
    Eq("ÄößŒ", Row(t, 0));
});

Test("Single Shift SS2", () =>
{
    var t = T();
    t.Feed("\u001b*0\u001bNq.");
    Eq("─.", Row(t, 0));
});

Test("Doppelte Breite halbiert die Zeilenlänge", () =>
{
    var t = T();
    t.Feed("\u001b#6" + new string('w', 45));
    Eq(LineSize.DoubleWidth, t.ScreenLine(0).Size);
    Eq(new string('w', 40), Row(t, 0));
    Eq(1, t.CursorRow);
});

Test("DECSC / DECRC sichern Position und Attribute", () =>
{
    var t = T();
    t.Feed("\u001b[3;7H\u001b[1m\u001b7\u001b[H\u001b[0mx\u001b8y");
    Eq('y', t.ScreenLine(2).Cells[6].Ch);
    Eq(true, t.ScreenLine(2).Cells[6].Attr.Has(CellFlags.Bold));
});

Test("Selektives Löschen respektiert DECSCA", () =>
{
    var t = T();
    t.Feed("\u001b[1\"qAB\u001b[0\"qCD\u001b[1;1H\u001b[?K");
    Eq("AB", Row(t, 0));
    t.Feed("\u001b[K");
    Eq("", Row(t, 0));
});

// ---------------------------------------------------------------- Modi & Berichte
Test("132 Spalten über DECCOLM", () =>
{
    var t = T();
    bool changed = false;
    t.SizeChanged += () => changed = true;
    t.Feed("abc\u001b[?3h");
    Eq(132, t.Cols); Eq(true, changed); Eq("", Row(t, 0));
    t.Feed(new string('x', 132));
    Eq(0, t.CursorRow);
    t.Feed("\u001b[?3l");
    Eq(80, t.Cols);
});

Test("Primary/Secondary DA melden VT420", () =>
{
    var t = T();
    var r = Replies(t);
    t.Feed("\u001b[c\u001b[>c");
    Eq(true, r[0].StartsWith("\u001b[?64;"), "DA1");
    Eq("\u001b[>41;10;0c", r[1]);
});

Test("Cursor-Positionsbericht (DSR 6) und Status", () =>
{
    var t = T();
    var r = Replies(t);
    t.Feed("\u001b[12;34H\u001b[6n\u001b[5n");
    Eq("\u001b[12;34R", r[0]);
    Eq("\u001b[0n", r[1]);
});

Test("8-Bit-Antworten nach S8C1T", () =>
{
    var t = T();
    var r = Replies(t);
    t.Feed("\u001b G\u001b[6n");
    Eq("\u009b1;1R", r[0]);
});

Test("DECRQM meldet Modi", () =>
{
    var t = T();
    var r = Replies(t);
    t.Feed("\u001b[?1h\u001b[?1$p\u001b[?7$p\u001b[?999$p");
    Eq("\u001b[?1;1$y", r[0]); Eq("\u001b[?7;1$y", r[1]); Eq("\u001b[?999;0$y", r[2]);
});

Test("DECRQSS für Scrollbereich", () =>
{
    var t = T();
    var r = Replies(t);
    t.Feed("\u001b[3;20r\u001bP$qr\u001b\\");
    Eq("\u001bP1$r3;20r\u001b\\", r[0]);
});

Test("Unbekannte Sequenzen und DCS-Strings stören nicht", () =>
{
    var t = T();
    t.Feed("A\u001b[?1049hB\u001bP1;1|17/41\u001b\\C\u001b]0;Titel\u0007D");
    Eq("ABCD", Row(t, 0));
});

Test("CAN bricht eine Sequenz ab", () =>
{
    var t = T();
    t.Feed("\u001b[12\u0018X");
    Eq("X", Row(t, 0));
});

Test("Soft Reset (DECSTR) und RIS", () =>
{
    var t = T();
    t.Feed("\u001b[?1h\u001b=\u001b[5;10r\u001b[!p");
    Eq(false, t.CursorKeysApplication); Eq(false, t.KeypadApplication);
    t.Feed("Text\u001bc");
    Eq("", Row(t, 0));
});

// ---------------------------------------------------------------- Tastatur
Test("Cursortasten normal und im Anwendungsmodus", () =>
{
    Eq("\u001b[A", KeyEncoder.Encode(VtKey.Up, false, false, false));
    Eq("\u001bOA", KeyEncoder.Encode(VtKey.Up, true, false, false));
});

Test("Ziffernblock numerisch und Anwendungsmodus", () =>
{
    Eq("7", KeyEncoder.Encode(VtKey.KP7, false, false, false));
    Eq("\u001bOw", KeyEncoder.Encode(VtKey.KP7, false, true, false));
    Eq("\u001bOl", KeyEncoder.Encode(VtKey.KPComma, false, true, false));
    Eq("\u001bOm", KeyEncoder.Encode(VtKey.KPMinus, false, true, false));
    Eq("\u001bOM", KeyEncoder.Encode(VtKey.KPEnter, false, true, false));
    Eq("\r", KeyEncoder.Encode(VtKey.KPEnter, false, false, false));
    Eq("\u001bOP", KeyEncoder.Encode(VtKey.PF1, false, false, false));
});

Test("Funktions- und Editiertasten", () =>
{
    Eq("\u001b[31~", KeyEncoder.Encode(VtKey.F17, false, false, false));
    Eq("\u001b[29~", KeyEncoder.Encode(VtKey.Do, false, false, false));
    Eq("\u001b[28~", KeyEncoder.Encode(VtKey.Help, false, false, false));
    Eq("\u001b[5~", KeyEncoder.Encode(VtKey.PrevScreen, false, false, false));
    Eq("\u001b[1~", KeyEncoder.Encode(VtKey.Find, false, false, false));
});

Test("Standardbelegung: Alt+F7 = F17, Bild auf = Prev Screen", () =>
{
    var k = KeyMap.CreateDefault();
    Eq(true, k.TryGet("Alt+F7", out var v)); Eq(VtKey.F17, v);
    Eq(true, k.TryGet("pageup", out v)); Eq(VtKey.PrevScreen, v);
    Eq(true, k.TryGet("NumLock", out v)); Eq(VtKey.PF1, v);
});

Test("Modifikatoren werden normalisiert", () =>
{
    Eq("Ctrl+Shift+Alt+F1", KeyMap.Normalize("Alt+Shift+Ctrl+F1"));
    var k = new KeyMap();
    k.Assign("alt+ctrl+X", VtKey.Do);
    Eq(true, k.TryGet("Ctrl+Alt+X", out var v)); Eq(VtKey.Do, v);
});

Test("Ausgehende Zeichen nach DEC MCS", () =>
{
    Eq(0xE4, CharSets.EncodeOutgoing('ä'));
    Eq(0xD7, CharSets.EncodeOutgoing('Œ'));
    Eq(-1, CharSets.EncodeOutgoing('€'));
});

// ---------------------------------------------------------------- Einstellungen & Telnet
Test("Einstellungen speichern und laden (inkl. Tastenbelegung)", () =>
{
    var path = Path.Combine(Path.GetTempPath(), $"vmsterm-test-{Guid.NewGuid():N}.json");
    try
    {
        var s = new AppSettings { Rows = 36 };
        s.KeyMap.Assign("Ctrl+F7", VtKey.F17);
        s.AddRecent(new ConnectionProfile { Host = "vms1", User = "system" });
        s.AddRecent(new ConnectionProfile { Host = "VMS1", User = "SYSTEM" });
        s.Save(path);
        var l = AppSettings.Load(path);
        Eq(36, l.Rows);
        Eq(1, l.RecentConnections.Count, "doppelte Einträge zusammengeführt");
        Eq(true, l.KeyMap.TryGet("Ctrl+F7", out var v)); Eq(VtKey.F17, v);
        Eq(true, l.KeyMap.TryGet("Alt+F7", out v), "Standardbelegung bleibt");
    }
    finally { File.Delete(path); }
});

Test("Telnet: Optionen aushandeln und Daten filtern", () =>
{
    var c = new TelnetConnection("x", 23, "vt420", 80, 24);
    var sent = new List<byte>();
    c.RawSink = b => sent.AddRange(b);
    var input = new byte[]
    {
        (byte)'h', 255, 253, 24, 255, 251, 1, 255, 250, 24, 1, 255, 240, (byte)'i', 255, 255, 255, 253, 31,
    };
    var outBuf = new byte[64];
    int n = c.Process(input, outBuf);
    Eq("hiÿ", Encoding.Latin1.GetString(outBuf, 0, n));
    var s = Encoding.Latin1.GetString(sent.ToArray());
    Eq(true, s.Contains("ÿý\u0001"), "DO ECHO");
    Eq(true, s.Contains("ÿú\u0018\u0000VT420ÿð"), "Terminaltyp");
    Eq(true, s.Contains("ÿú\u001f\u0000P\u0000\u0018ÿð"), "Fenstergröße 80x24");
});

Test("Telnet: CR wird ohne Binärmodus als CR NUL gesendet", () =>
{
    var c = new TelnetConnection("x", 23, "vt420", 80, 24);
    var sent = new List<byte>();
    c.RawSink = b => sent.AddRange(b);
    c.Send(new byte[] { 13, 255 });
    Eq("0D-00-FF-FF", BitConverter.ToString(sent.ToArray()));
});

// ---------------------------------------------------------------- Ausführen
int ok = 0, fail = 0;
foreach (var (name, body) in tests)
{
    try { body(); ok++; Console.WriteLine($"  OK    {name}"); }
    catch (Exception ex) { fail++; Console.WriteLine($"  FEHLER {name}: {ex.Message}"); }
}
Console.WriteLine($"\n{ok} bestanden, {fail} fehlgeschlagen");
return fail == 0 ? 0 : 1;
