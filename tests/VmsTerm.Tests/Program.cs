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

Test("Host-Statuszeile (DECSSDT/DECSASD) lässt Bildschirm, Cursor und Attribute unberührt", () =>
{
    var t = T(132, 24);
    t.Feed("\u001b[1;1H\u001b#3KOBLENZ\u001b[2;1H\u001b#4KOBLENZ\u001b[12;1HPROMPT> cd hoog_bde\r\n");
    t.Feed("\u001b[2$~\u001b[1$}\u001b[1;1H\u001b[7mNODE::DISK:[DIR]\u001b[0$}\r\nPROMPT> ");
    Eq("KOBLENZ", Row(t, 0));
    Eq("KOBLENZ", Row(t, 1));
    Eq("PROMPT>", Row(t, 13));
    Eq(CellFlags.None, t.ScreenLine(13).Cells[0].Attr.Flags);
    Eq("NODE::DISK:[DIR]", t.HostStatusLine!.GetText().TrimEnd());
    Eq(true, t.HostStatusLine.Cells[0].Attr.Has(CellFlags.Reverse));
});

Test("Host-Statuszeile: neuer Text ersetzt den alten, Teilaktualisierung bleibt möglich", () =>
{
    var t = T();
    string St() => t.HostStatusLine!.GetText().TrimEnd();
    t.Feed("\u001b[2$~\u001b[1$}\u001b[1;1H\u001b[7mNODE: [LANG.VERZEICHNIS]\u001b[0$}");
    t.Feed("\u001b[1$}\u001b[1;1H\u001b[7mNODE:\u001b[1;7H[KURZ]\u001b[0$}");
    Eq("NODE: [KURZ]", St());
    Eq(false, t.HostStatusLine!.Cells[15].Attr.Has(CellFlags.Reverse), "kein inverser Rest");
    t.Feed("\u001b[1$}\u001b[1;7H[NEU!]\u001b[0$}");
    Eq("NODE: [NEU!]", St(), "Teilaktualisierung");
    t.Feed("\u001b[1$}\u001b[M\u001b[0$}");
    Eq("", St(), "DL leert die Zeile");
});

Test("Host-Statuszeile: zu langer Text, Zeilenvorschub, Abschalten und Reset", () =>
{
    var t = T();
    var replies = Replies(t);
    t.Feed("main\u001b[2$~\u001b[1$}" + new string('s', 100) + "\r\nAB\u001b[K\u001bP$q$}\u001b\\");
    Eq("AB", t.HostStatusLine!.GetText().TrimEnd());
    Eq("\u001bP1$r1$}\u001b\\", replies[^1]);
    Eq("main", Row(t, 0)); Eq(0, t.CursorRow); Eq(4, t.CursorCol);
    t.Feed("\u001b[0$~X");
    Eq(true, t.HostStatusLine is null);
    Eq("mainX", Row(t, 0), "Abschalten kehrt zum Hauptbildschirm zurück");
    t.Feed("\u001b[2$~\u001b[1$}status\u001b[!pY");
    Eq("mainXY", Row(t, 0), "Soft-Reset kehrt zum Hauptbildschirm zurück");
    t.Feed("\u001b[?3h\u001b[1$}\u001b[120GZ\u001b[0$}");
    Eq('Z', t.HostStatusLine!.Cells[119].Ch, "132 Spalten");
    t.Feed("\u001bc");
    Eq(true, t.HostStatusLine is null);
});

Test("Prompt nach einer Maske erscheint ohne deren Attribute", () =>
{
    var t = T();
    CellFlags At(int r, int c) => t.ScreenLine(r).Cells[c].Attr.Flags;
    t.Feed("\u001b[5;1H\u001b[1;7mFELD\u001b[10;1H\r\nAS2ED_");
    t.Feed("TEST> ");
    Eq(CellFlags.None, At(10, 0)); Eq(CellFlags.None, At(10, 11));
    Eq(CellFlags.Bold | CellFlags.Reverse, At(4, 0), "Maske bleibt unverändert");
    t.Feed("dir\r\nDatei");
    Eq(CellFlags.None, At(10, 12)); Eq(CellFlags.None, At(11, 0), "Ausgabe danach");
    t.Feed("\u001b[7m\r\n$ ");
    Eq(CellFlags.None, At(12, 0), "Standard-Prompt");
});

Test("Prompt-Erkennung lässt Masken und eigene Prompt-Attribute in Ruhe", () =>
{
    bool Reversed(string s, bool on = true)
    {
        var t = T();
        t.ResetAttributesAtPrompt = on;
        t.Feed(s);
        t.Feed("X");
        return t.ScreenLine(t.CursorRow).Cells[t.CursorCol - 1].Attr.Has(CellFlags.Reverse);
    }
    Eq(true, Reversed("\u001b[7m\u001b[5;1HWeiter>"), "per CUP positioniert");
    Eq(true, Reversed("\r\n\u001b[7mNODE> "), "Prompt mit eigenem Attribut");
    Eq(true, Reversed("\u001b[7m\r\nBitte Wert> "), "mehrere Wörter");
    Eq(true, Reversed("\u001b[7m\r\nText"), "gewöhnlicher Text");
    Eq(true, Reversed("\u001b[7m\r\nNODE> ", on: false), "abgeschaltet");
    Eq(false, Reversed("\u001b[7m\r\nNODE> "));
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
    Eq("\u001b[?64;1;6;9;22c", r[0], "DA1 meldet nur Umgesetztes");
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

Test("Scrollback: gelöschter Bildschirm bleibt erhalten", () =>
{
    var t = T();
    t.Feed("Maske 1\r\nZeile 2\r\nZeile 3");
    t.Feed("\u001b[2J\u001b[HMaske 2");
    Eq(3, t.ScrollbackCount, "drei Zeilen, ohne leere Zeilen darunter");
    Eq("Maske 2", Row(t, 0));
    t.Feed("\u001b[H\u001b[JMaske 3");
    Eq(4, t.ScrollbackCount, "ESC[H ESC[J ab Zeile 1 zählt wie Bildschirm löschen");
    t.Feed("\u001b[5;1H\u001b[J");
    Eq(4, t.ScrollbackCount, "Löschen ab Zeile 5 übernimmt nichts");
    t.Feed("\u001b[2J");
    t.Feed("\u001b[2J");
    Eq(5, t.ScrollbackCount, "leerer Bildschirm übernimmt nichts");
    t.FullReset();
    Eq(5, t.ScrollbackCount, "Reset eines leeren Bildschirms");
    t.Feed("vor Reset");
    t.FullReset();
    Eq(6, t.ScrollbackCount, "Reset übernimmt den Bildschirm");
    Eq("", Row(t, 0));

    var off = T();
    off.ScrollbackOnErase = false;
    off.Feed("Text\u001b[2J");
    Eq(0, off.ScrollbackCount, "abschaltbar");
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

Test("Telnet: Keepalive schickt IAC NOP", () =>
{
    var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    listener.Start();
    try
    {
        int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        using var c = new TelnetConnection("127.0.0.1", port, "vt420", 80, 24)
            { KeepAliveInterval = TimeSpan.FromMilliseconds(50) };
        c.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();
        using var server = listener.AcceptTcpClient();
        server.ReceiveTimeout = 5000;
        var buf = new byte[10]; // 6 Bytes Aushandlung, danach zweimal IAC NOP
        server.GetStream().ReadExactly(buf);
        Eq("FF-FB-18-FF-FB-1F-FF-F1-FF-F1", BitConverter.ToString(buf));
    }
    finally { listener.Stop(); }
});

Test("Einstellungen: zwei Fenster überschreiben sich nicht", () =>
{
    var path = Path.Combine(Path.GetTempPath(), $"vmsterm-test-{Guid.NewGuid():N}.json");
    try
    {
        new AppSettings().Save(path);
        var a = AppSettings.Load(path);
        var b = AppSettings.Load(path);

        var map = a.KeyMap.Clone();
        map.Assign("Ctrl+F7", VtKey.F17);
        a.Update(s => s.KeyMap = map, path);
        a.Update(s => s.KnownHosts["vms1:22"] = "SHA256:abc", path);
        b.Update(s => s.AddRecent(new ConnectionProfile { Host = "vms2" }), path);
        b.Update(s => s.WindowWidth = 900, path); // wie beim Schließen des älteren Fensters

        var l = AppSettings.Load(path);
        Eq(true, l.KeyMap.TryGet("Ctrl+F7", out _), "Tastenbelegung aus Fenster A");
        Eq("SHA256:abc", l.KnownHosts["vms1:22"]);
        Eq("vms2", l.RecentConnections.Single().Host);
        Eq(900, l.WindowWidth);

        Eq(false, b.KnownHosts.ContainsKey("vms1:22"));
        b.RefreshConnections(path);
        Eq("SHA256:abc", b.KnownHosts["vms1:22"], "Schlüssel aus Fenster A übernommen");

        File.Delete(path);
        b.Update(s => s.Rows = 30, path);
        Eq("vms2", AppSettings.Load(path).RecentConnections.Single().Host, "gelöschte Datei: eigener Stand");

        File.WriteAllText(path, "{ kaputt");
        b.Update(s => s.Rows = 31, path);
        Eq(31, AppSettings.Load(path).Rows, "defekte Datei: eigener Stand");
    }
    finally { File.Delete(path); }
});

Test("Einstellungen: gleichzeitige Änderungen gehen nicht verloren", () =>
{
    var path = Path.Combine(Path.GetTempPath(), $"vmsterm-test-{Guid.NewGuid():N}.json");
    try
    {
        new AppSettings().Save(path);
        Parallel.For(0, 4, w =>
        {
            var s = AppSettings.Load(path);
            for (int i = 0; i < 10; i++) s.Update(x => x.KnownHosts[$"vms{w}-{i}:22"] = "x", path);
        });
        Eq(40, AppSettings.Load(path).KnownHosts.Count);
    }
    finally { File.Delete(path); }
});

Test("Tastenbelegung: entfernte Standardtaste bleibt nach Speichern entfernt", () =>
{
    var path = Path.Combine(Path.GetTempPath(), $"vmsterm-test-{Guid.NewGuid():N}.json");
    try
    {
        var s = new AppSettings();
        Eq(true, s.KeyMap.Remove("Alt+F7"));
        Eq(true, s.KeyMap.Remove("shift+f7"), "Entfernen ohne Rücksicht auf Schreibweise");
        s.KeyMap.Assign("Ctrl+F7", VtKey.F17);
        s.Save(path);
        var l = AppSettings.Load(path);
        Eq(false, l.KeyMap.TryGet("Alt+F7", out _), "Alt+F7 entfernt");
        Eq(false, l.KeyMap.TryGet("Shift+F7", out _), "Shift+F7 entfernt");
        Eq("Ctrl+F7", string.Join(",", l.KeyMap.KeysFor(VtKey.F17)));

        l.KeyMap.Clear();
        l.Save(path);
        Eq(0, AppSettings.Load(path).KeyMap.Bindings.Count(), "leere Belegung bleibt leer");
    }
    finally { File.Delete(path); }
});

Test("Farbschema wird mit Namen gespeichert, auch die neuen", () =>
{
    var path = Path.Combine(Path.GetTempPath(), $"vmsterm-test-{Guid.NewGuid():N}.json");
    try
    {
        new AppSettings { Colors = ColorScheme.SolarizedDark }.Save(path);
        Eq(true, File.ReadAllText(path).Contains("\"SolarizedDark\""), "Name in der Datei");
        Eq(ColorScheme.SolarizedDark, AppSettings.Load(path).Colors);
        File.WriteAllText(path, "{ \"Colors\": \"AmberOnBlack\" }");
        Eq(ColorScheme.AmberOnBlack, AppSettings.Load(path).Colors, "alte Datei");
    }
    finally { File.Delete(path); }
});

Test("Hervorhebungen: Attribute werden zu Farben", () =>
{
    var h = Highlights.CreatePreset();
    const int Fg = 0xD2D2D2, Bg = 0x000000;
    int f = Fg, b = Bg;
    h.Apply(CellFlags.Bold, ref f, ref b); Eq(0xFFFF40, f, "fett gelb"); Eq(Bg, b);
    f = Fg; b = Bg;
    h.Apply(CellFlags.Underline | CellFlags.Bold, ref f, ref b); Eq(0x3CD23C, f, "unterstrichen vor fett");
    f = Fg; b = Bg;
    h.Apply(CellFlags.Reverse, ref f, ref b); Eq(Bg, f, "Feldtext"); Eq(0xF0F0F0, b, "helles Feld");
    f = Fg; b = Bg;
    h.Apply(CellFlags.Reverse | CellFlags.Bold, ref f, ref b); Eq(0xFFFF40, b, "gelbes Feld");
    f = Fg; b = Bg;
    Eq(false, h.Apply(CellFlags.Blink, ref f, ref b), "Blinken ohne Farbe blinkt weiter"); Eq(Fg, f);
    h.Blink = "#ff00ff";
    Eq(true, h.Apply(CellFlags.Blink, ref f, ref b), "Blinken als Farbe"); Eq(0xFF00FF, f);
    Eq("#FF00FF", h.Blink, "Schreibweise vereinheitlicht");
    h.Reverse = null; h.BoldReverse = null;
    f = Fg; b = Bg;
    h.Apply(CellFlags.Reverse, ref f, ref b); Eq(Bg, f); Eq(Fg, b, "ohne Farbe: normal invers");
    h.Reverse = "#F0F0F0";
    f = 0x141414; b = 0xFAFAF6; // helles Schema
    h.Apply(CellFlags.Reverse, ref f, ref b); Eq(0x141414, f, "helles Schema: dunkler Text im hellen Feld");
    h.Cursor = "kaputt";
    Eq(null, h.CursorColor, "ungültige Farbe wird ignoriert");
});

Test("Hervorhebungen werden gespeichert und geladen", () =>
{
    var path = Path.Combine(Path.GetTempPath(), $"vmsterm-test-{Guid.NewGuid():N}.json");
    try
    {
        new AppSettings { Highlights = Highlights.CreatePreset() }.Save(path);
        var l = AppSettings.Load(path);
        Eq(true, l.Highlights.Enabled);
        Eq("#FFFF40", l.Highlights.Bold);
        Eq(0x2850FF, l.Highlights.CursorColor ?? -1);
        Eq(null, l.Highlights.Blink);
        File.WriteAllText(path, "{ \"Colors\": \"Nord\" }");
        Eq(false, AppSettings.Load(path).Highlights.Enabled, "alte Datei: aus");
    }
    finally { File.Delete(path); }
});

// ---------------------------------------------------------------- SSH: ssh-dss
Test("ssh-dss: gültige Signatur wird angenommen, verfälschte abgelehnt", () =>
{
    var (key, sign) = Dss.CreateKey(seed: 1);
    var data = Encoding.ASCII.GetBytes("Austausch-Hash H");
    var sig = sign(data);
    Eq(40, sig.Length);
    var parsed = DssPublicKey.Parse(key.Blob);
    Eq(true, parsed.Verify(data, sig), "nackte Signatur");
    Eq(true, parsed.Verify(data, Dss.Wrap("ssh-dss", sig)), "Signatur mit Typ-Hülle");
    Eq(false, parsed.Verify(Encoding.ASCII.GetBytes("Austausch-Hash h"), sig), "andere Daten");
    var bad = (byte[])sig.Clone(); bad[39] ^= 1;
    Eq(false, parsed.Verify(data, bad), "verfälschtes s");
    Eq(false, parsed.Verify(data, Dss.Wrap("ssh-rsa", sig)), "falscher Typ");
    Eq(false, parsed.Verify(data, sig[..39]), "zu kurz");
    var (other, _) = Dss.CreateKey(seed: 2);
    Eq(false, DssPublicKey.Parse(other.Blob).Verify(data, sig), "anderer Schlüssel");
});

Test("ssh-dss: Prüfung stimmt mit der DSA-Implementierung des Systems überein", () =>
{
    var (key, sign) = Dss.CreateKey(seed: 3);
    var data = Encoding.ASCII.GetBytes("Gegenprobe");
    var sig = sign(data);
    using var dsa = System.Security.Cryptography.DSA.Create();
    try
    {
        dsa.ImportParameters(new System.Security.Cryptography.DSAParameters
        {
            P = Dss.Fixed(key.P, 128), Q = Dss.Fixed(key.Q, 20), G = Dss.Fixed(key.G, 128), Y = Dss.Fixed(key.Y, 128),
        });
    }
    catch (PlatformNotSupportedException) { return; } // DSA fehlt auf diesem System: Gegenprobe entfällt
    Eq(true, dsa.VerifyData(data, sig, System.Security.Cryptography.HashAlgorithmName.SHA1), "System-DSA");
    Eq(true, DssPublicKey.Parse(key.Blob).Verify(data, sig), "eigene Prüfung");
});

Test("ssh-dss: falscher Schlüsseltyp wird erkannt", () =>
{
    var blob = Dss.Wrap("ssh-rsa", new byte[] { 1, 2, 3 });
    try { DssPublicKey.Parse(blob); throw new Exception("keine Ausnahme"); }
    catch (FormatException) { }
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

/// <summary>Erzeugt DSA-Testschlüssel (1024/160 Bit) und signiert damit, ohne die DSA-Funktionen des Systems.</summary>
static class Dss
{
    public static (DssPublicKey Key, Func<byte[], byte[]> Sign) CreateKey(int seed)
    {
        var rnd = new Random(seed);
        var q = RandomPrime(rnd, 160);
        System.Numerics.BigInteger p;
        while (true)
        {
            var k = RandomBits(rnd, 1024 - 160);
            p = k * q + 1;
            if (p.GetBitLength() == 1024 && IsProbablePrime(p, rnd)) break;
        }
        System.Numerics.BigInteger g = 1;
        for (System.Numerics.BigInteger h = 2; g == 1; h++) g = System.Numerics.BigInteger.ModPow(h, (p - 1) / q, p);
        var x = RandomBits(rnd, 159) + 1;
        var y = System.Numerics.BigInteger.ModPow(g, x, p);
        var blob = Concat(Str("ssh-dss"), Mpint(p), Mpint(q), Mpint(g), Mpint(y));
        var key = new DssPublicKey(p, q, g, y, blob);

        byte[] Sign(byte[] data)
        {
            var z = new System.Numerics.BigInteger(System.Security.Cryptography.SHA1.HashData(data), isUnsigned: true, isBigEndian: true);
            while (true)
            {
                var kk = RandomBits(rnd, 159) + 1;
                var r = System.Numerics.BigInteger.ModPow(g, kk, p) % q;
                var s = System.Numerics.BigInteger.ModPow(kk, q - 2, q) * (z + x * r) % q;
                if (r.IsZero || s.IsZero) continue;
                return Concat(Fixed(r, 20), Fixed(s, 20));
            }
        }
        return (key, Sign);
    }

    public static byte[] Fixed(System.Numerics.BigInteger v, int len)
    {
        var b = v.ToByteArray(isUnsigned: true, isBigEndian: true);
        var r = new byte[len];
        b.CopyTo(r, len - b.Length);
        return r;
    }

    public static byte[] Wrap(string name, byte[] payload) => Concat(Str(name), Bytes(payload));

    static byte[] Str(string s) => Bytes(Encoding.ASCII.GetBytes(s));
    static byte[] Mpint(System.Numerics.BigInteger v) => Bytes(v.ToByteArray(isUnsigned: false, isBigEndian: true));
    static byte[] Bytes(byte[] b)
    {
        var r = new byte[4 + b.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(r, b.Length);
        b.CopyTo(r, 4);
        return r;
    }
    static byte[] Concat(params byte[][] parts) => parts.SelectMany(x => x).ToArray();

    static System.Numerics.BigInteger RandomBits(Random rnd, int bits)
    {
        var b = new byte[(bits + 7) / 8];
        rnd.NextBytes(b);
        int extra = b.Length * 8 - bits;
        b[0] &= (byte)(0xFF >> extra);
        b[0] |= (byte)(0x80 >> extra);
        return new System.Numerics.BigInteger(b, isUnsigned: true, isBigEndian: true);
    }

    static System.Numerics.BigInteger RandomPrime(Random rnd, int bits)
    {
        while (true)
        {
            var c = RandomBits(rnd, bits) | 1;
            if (IsProbablePrime(c, rnd)) return c;
        }
    }

    static bool IsProbablePrime(System.Numerics.BigInteger n, Random rnd)
    {
        foreach (int sp in new[] { 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37 })
            if (n % sp == 0) return n == sp;
        var d = n - 1; int r = 0;
        while (d.IsEven) { d >>= 1; r++; }
        for (int i = 0; i < 32; i++)
        {
            var a = RandomBits(rnd, (int)n.GetBitLength() - 2) + 2;
            var x = System.Numerics.BigInteger.ModPow(a, d, n);
            if (x == 1 || x == n - 1) continue;
            bool composite = true;
            for (int j = 1; j < r; j++)
            {
                x = System.Numerics.BigInteger.ModPow(x, 2, n);
                if (x == n - 1) { composite = false; break; }
            }
            if (composite) return false;
        }
        return true;
    }
}
