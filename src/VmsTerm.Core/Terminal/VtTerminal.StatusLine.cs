namespace VmsTerm.Core.Terminal;

/// <summary>
/// Vom Host beschreibbare Statuszeile des VT420 (DECSSDT wählt die Art, DECSASD das aktive Ziel).
/// Sie hat eigenen Inhalt, Cursor und eigene Attribute. Solange sie aktiv ist, darf nichts davon auf
/// dem Hauptbildschirm landen, sonst überschreibt der Statustext dort die oberste Zeile.
/// </summary>
public sealed partial class VtTerminal
{
    /// <summary>Einzeiliges Terminal als Puffer der Statuszeile; entsteht bei der ersten Benutzung.</summary>
    private VtTerminal? _status;
    private bool _statusActive;
    private bool _statusSelected; // gerade ausgewählt, noch nichts geschrieben
    private int _statusType; // 0 = keine, 1 = Anzeige des Terminals, 2 = vom Host beschreibbar

    /// <summary>Die Statuszeile des Hosts oder null, wenn keine anzuzeigen ist.</summary>
    public Line? HostStatusLine => _statusType == 2 ? StatusBuffer._lines[0] : null;

    private VtTerminal StatusBuffer => _status ??= new VtTerminal(Cols, 1, 0) { AutoWrap = false };

    private void SelectActiveDisplay(int mode)
    {
        if (mode is not (0 or 1)) return;
        _statusSelected = mode == 1 && !_statusActive;
        _statusActive = mode == 1;
    }

    private void SelectStatusDisplayType(int type)
    {
        if (type is < 0 or > 2) return;
        if (type != _statusType) _status = null; // beim Wechsel der Art beginnt die Zeile leer
        _statusType = type;
        if (type != 2) _statusActive = false;
    }

    private void ResetStatusDisplay()
    {
        _status = null;
        _statusType = 0;
        _statusActive = false;
    }

    // Die folgenden Methoden geben true zurück, wenn die Funktion für die Statuszeile erledigt (oder dort
    // wirkungslos) ist. Alles Übrige, etwa Modi, Berichte und Reset, betrifft weiterhin das ganze Terminal.

    private void StatusPrint(byte b)
    {
        // Prozeduren schreiben den neuen Text oft ab Spalte 1, ohne den alten zu löschen. Das VT420 löscht hier
        // nicht von sich aus; ohne diese Abweichung blieben Reste eines längeren Textes stehen. Beginnt die
        // Ausgabe weiter rechts, wird nur ein Teil aktualisiert und der Rest bleibt.
        if (_statusSelected && StatusBuffer.CursorCol == 0) StatusBuffer._lines[0].Clear(CellAttr.Default);
        _statusSelected = false;
        StatusBuffer.Print(b);
    }

    private bool StatusExecute(byte b)
    {
        switch (b)
        {
            case 0x08: case 0x09: case 0x0D: case 0x0E: case 0x0F: case 0x88: case 0x8E: case 0x8F:
                StatusBuffer.Execute(b);
                return true;
            case 0x0A: case 0x0B: case 0x0C: case 0x84: case 0x85: case 0x8D: // nur eine Zeile: kein Vorschub
                return true;
            default:
                return false;
        }
    }

    private bool StatusEsc(string im, byte final)
    {
        if (im.Length == 0)
        {
            if ("78HNOno~}|".Contains((char)final)) { StatusBuffer.EscDispatch(im, final); return true; }
            return "DEM".Contains((char)final);
        }
        if ("()*+-./".Contains(im[0])) { StatusBuffer.EscDispatch(im, final); return true; }
        return im[0] == '#';
    }

    private bool StatusCsi(char pm, IReadOnlyList<int> p, string im, byte final)
    {
        char f = (char)final;
        bool own = (pm, im) switch
        {
            ('\0', "") => "@CDGHIJKLMPXZ`abfgmsu".Contains(f),
            ('?', "") => f is 'J' or 'K',
            ('\0', "\"") => f == 'q',
            _ => false,
        };
        // Einfüge-Modus gilt für die Anzeige, in die gerade geschrieben wird
        if (pm == '\0' && im.Length == 0 && (f is 'h' or 'l') && p.Count == 1 && p[0] == 4) own = true;
        if (own) { StatusBuffer.CsiDispatch(pm, p, im, final); return true; }

        // Zeilenbewegung, Scrollen und Ränder gibt es in einer einzelnen Zeile nicht
        return pm == '\0' && im.Length == 0 && "ABEFSTder".Contains(f);
    }
}
