using System.Text;

namespace VmsTerm.Core.Terminal;

/// <summary>
/// VT420-Emulation: verarbeitet den Datenstrom vom Host und hält den Bildschirminhalt.
/// Alle Zugriffe von außen müssen unter <see cref="SyncRoot"/> erfolgen.
/// </summary>
public sealed partial class VtTerminal : IVtHandler
{
    public object SyncRoot { get; } = new();

    // ---- Bildschirm ----
    public int Cols { get; private set; }
    public int Rows { get; private set; }
    private Line[] _lines;
    private readonly List<Line> _scrollback = new();
    public int ScrollbackLimit { get; set; }
    /// <summary>
    /// Bildschirminhalt, der gelöscht wird (ganzer Bildschirm, Reset, 80/132-Umschaltung), vorher in den Scrollback
    /// übernehmen. VMS-Masken bauen den Bildschirm per Löschen neu auf statt zu scrollen; ohne das wären ältere Masken weg.
    /// </summary>
    public bool ScrollbackOnErase { get; set; } = true;
    /// <summary>Anzahl der Zeilen, die oben aus dem Scrollback entfernt wurden (für stabile Auswahl-Koordinaten).</summary>
    public long ScrollbackDropped { get; private set; }
    public int ScrollbackCount => _scrollback.Count;

    // ---- Cursor ----
    public int CursorRow { get; private set; }
    public int CursorCol { get; private set; }
    private bool _pendingWrap;
    private CellAttr _attr = CellAttr.Default;

    // ---- Ränder / Tabs ----
    private int _top, _bottom;
    private bool[] _tabs;

    // ---- Modi ----
    public bool AutoWrap { get; private set; } = true;
    public bool OriginMode { get; private set; }
    public bool InsertMode { get; private set; }
    public bool NewLineMode { get; private set; }
    public bool CursorKeysApplication { get; private set; }
    public bool KeypadApplication { get; private set; }
    public bool ReverseScreen { get; private set; }
    public bool CursorVisible { get; private set; } = true;
    /// <summary>DECBKM: true = Rücktaste sendet BS, false = DEL.</summary>
    public bool BackarrowSendsBackspace { get; private set; }
    public bool EightBitControls { get; private set; }
    public bool Is132Columns => Cols == 132;

    // ---- Zeichensätze ----
    private readonly CharSet[] _g = new CharSet[4];
    private int _gl, _gr;
    private int _singleShift = -1;

    // ---- gespeicherter Cursor (DECSC) ----
    private SavedCursor _saved;

    private readonly VtParser _parser;

    /// <summary>Antworten an den Host (DA, DSR, ...).</summary>
    public event Action<byte[]>? Reply;
    public event Action? Bell;
    /// <summary>Wird ausgelöst, wenn der Host per DECCOLM zwischen 80 und 132 Spalten umschaltet.</summary>
    public event Action? SizeChanged;

    /// <summary>Erhöht sich bei jeder Änderung des Inhalts.</summary>
    public long Version { get; private set; }

    public VtTerminal(int cols = 80, int rows = 24, int scrollback = 5000)
    {
        Cols = cols;
        Rows = rows;
        ScrollbackLimit = scrollback;
        _lines = NewLines(rows, cols);
        _tabs = DefaultTabs(cols);
        _parser = new VtParser(this);
        FullReset();
    }

    // =====================================================================
    // Öffentliche API
    // =====================================================================

    public void Feed(ReadOnlySpan<byte> data)
    {
        _parser.Feed(data);
        ResetAttributesIfPrompt();
        Version++;
    }

    public void Feed(string ascii) => Feed(Encoding.Latin1.GetBytes(ascii));

    /// <summary>Zeile im kombinierten Bereich: negative Werte = Scrollback (-1 = jüngste Zeile).</summary>
    public Line GetLine(int row)
    {
        if (row >= 0) return _lines[row];
        return _scrollback[_scrollback.Count + row];
    }

    public Line ScreenLine(int row) => _lines[row];

    /// <summary>Ändert die Zeilenzahl (lokale Einstellung, nicht vom Host).</summary>
    public void SetRows(int rows)
    {
        rows = Math.Clamp(rows, 6, 72);
        if (rows == Rows) return;
        var n = NewLines(rows, Cols);
        // Inhalt unten ausrichten, damit der Cursorbereich erhalten bleibt
        int shift = Math.Max(0, CursorRow + 1 - rows);
        for (int i = 0; i < shift; i++) PushScrollback(_lines[i]);
        for (int r = 0; r < rows; r++)
        {
            int src = r + shift;
            if (src < Rows) n[r] = _lines[src];
        }
        _lines = n;
        Rows = rows;
        CursorRow = Math.Clamp(CursorRow - shift, 0, rows - 1);
        _top = 0;
        _bottom = rows - 1;
        Version++;
    }

    public void ClearScrollback()
    {
        ScrollbackDropped += _scrollback.Count;
        _scrollback.Clear();
        Version++;
    }

    public void SendReply(string s)
    {
        if (EightBitControls)
        {
            s = s.Replace("\u001b[", "\u009b").Replace("\u001bP", "\u0090").Replace("\u001b\\", "\u009c");
        }
        Reply?.Invoke(Encoding.Latin1.GetBytes(s));
    }

    // =====================================================================
    // IVtHandler
    // =====================================================================

    public void Print(byte b)
    {
        if (_statusActive) { StatusPrint(b); return; }
        char c;
        if (_singleShift >= 0)
        {
            var set = _g[_singleShift];
            c = b >= 0xA0 ? CharSets.MapUpper(set, b) : CharSets.Map94(set, b);
            _singleShift = -1;
        }
        else if (b >= 0xA0)
        {
            c = CharSets.MapUpper(_g[_gr], b);
        }
        else
        {
            c = CharSets.Map94(_g[_gl], b);
        }
        PutChar(c);
        TrackPromptChar();
    }

    public void Execute(byte b)
    {
        if (_statusActive && StatusExecute(b)) return;
        ExecuteMain(b);
        TrackPromptControl(b);
    }

    private void ExecuteMain(byte b)
    {
        switch (b)
        {
            case 0x07: Bell?.Invoke(); break;
            case 0x08: Backspace(); break;
            case 0x09: Tab(1); break;
            case 0x0A:
            case 0x0B:
            case 0x0C:
                Index();
                if (NewLineMode) CarriageReturn();
                break;
            case 0x0D: CarriageReturn(); break;
            case 0x0E: _gl = 1; break; // SO
            case 0x0F: _gl = 0; break; // SI
            case 0x84: Index(); break;                     // IND
            case 0x85: CarriageReturn(); Index(); break;   // NEL
            case 0x88: _tabs[CursorCol] = true; break;     // HTS
            case 0x8D: ReverseIndex(); break;              // RI
            case 0x8E: _singleShift = 2; break;            // SS2
            case 0x8F: _singleShift = 3; break;            // SS3
        }
    }

    public void EscDispatch(string im, byte final)
    {
        if (_statusActive && StatusEsc(im, final)) return;
        _promptLength = -1;
        char f = (char)final;
        if (im.Length == 0)
        {
            switch (f)
            {
                case '7': SaveCursor(); break;
                case '8': RestoreCursor(); break;
                case 'D': Index(); break;
                case 'E': CarriageReturn(); Index(); break;
                case 'H': _tabs[CursorCol] = true; break;
                case 'M': ReverseIndex(); break;
                case 'N': _singleShift = 2; break;
                case 'O': _singleShift = 3; break;
                case '=': KeypadApplication = true; break;
                case '>': KeypadApplication = false; break;
                case 'c': FullReset(); break;
                case 'n': _gl = 2; break;
                case 'o': _gl = 3; break;
                case '~': _gr = 1; break;
                case '}': _gr = 2; break;
                case '|': _gr = 3; break;
                case 'Z': SendPrimaryDA(); break;
            }
            return;
        }

        switch (im[0])
        {
            case '#':
                switch (f)
                {
                    case '3': SetLineSize(LineSize.DoubleHeightTop); break;
                    case '4': SetLineSize(LineSize.DoubleHeightBottom); break;
                    case '5': SetLineSize(LineSize.Normal); break;
                    case '6': SetLineSize(LineSize.DoubleWidth); break;
                    case '8': AlignmentTest(); break;
                }
                break;
            case '(': case ')': case '*': case '+':
            case '-': case '.': case '/':
                if (CharSets.TryParseDesignation(im, final, out var set))
                {
                    int idx = im[0] switch { '(' => 0, ')' or '-' => 1, '*' or '.' => 2, _ => 3 };
                    _g[idx] = set;
                }
                break;
            case ' ':
                if (f == 'F') EightBitControls = false;
                else if (f == 'G') EightBitControls = true;
                break;
        }
    }

    public void CsiDispatch(char pm, IReadOnlyList<int> p, string im, byte final)
    {
        if (_statusActive && StatusCsi(pm, p, im, final)) return;
        _promptLength = -1;
        char f = (char)final;
        int P(int i, int def = 1) => i < p.Count && p[i] > 0 ? p[i] : def;
        int P0(int i) => i < p.Count && p[i] >= 0 ? p[i] : 0;

        if (im.Length > 0)
        {
            CsiWithIntermediate(pm, p, im, f);
            return;
        }

        if (pm == '?')
        {
            switch (f)
            {
                case 'h': for (int i = 0; i < p.Count; i++) SetDecMode(p[i], true); break;
                case 'l': for (int i = 0; i < p.Count; i++) SetDecMode(p[i], false); break;
                case 'J': EraseDisplay(P0(0), selective: true); break;
                case 'K': EraseLine(P0(0), selective: true); break;
                case 'n': DeviceStatusDec(P0(0)); break;
            }
            return;
        }
        if (pm == '>')
        {
            if (f == 'c') SendReply("\u001b[>41;10;0c");
            return;
        }
        if (pm != '\0') return;

        switch (f)
        {
            case '@': InsertChars(P(0)); break;
            case 'A': CursorUp(P(0)); break;
            case 'B': CursorDown(P(0)); break;
            case 'C': CursorForward(P(0)); break;
            case 'D': CursorBack(P(0)); break;
            case 'E': CursorDown(P(0)); CarriageReturn(); break;
            case 'F': CursorUp(P(0)); CarriageReturn(); break;
            case 'G': case '`': SetCol(P(0) - 1); break;
            case 'H': case 'f': SetCursorPosition(P(0) - 1, P(1) - 1); break;
            case 'I': Tab(P(0)); break;
            case 'J': EraseDisplay(P0(0), selective: false); break;
            case 'K': EraseLine(P0(0), selective: false); break;
            case 'L': InsertLines(P(0)); break;
            case 'M': DeleteLines(P(0)); break;
            case 'P': DeleteChars(P(0)); break;
            case 'S': for (int i = 0; i < P(0); i++) ScrollUp(_top, _bottom); break;
            case 'T': for (int i = 0; i < P(0); i++) ScrollDown(_top, _bottom); break;
            case 'X': EraseChars(P(0)); break;
            case 'Z': BackTab(P(0)); break;
            case 'a': CursorForward(P(0)); break;
            case 'b': Repeat(P(0)); break;
            case 'c': if (P0(0) == 0) SendPrimaryDA(); break;
            case 'd': SetRowAbsolute(P(0) - 1); break;
            case 'e': CursorDown(P(0)); break;
            case 'g': ClearTabs(P0(0)); break;
            case 'h': for (int i = 0; i < p.Count; i++) SetAnsiMode(p[i], true); break;
            case 'l': for (int i = 0; i < p.Count; i++) SetAnsiMode(p[i], false); break;
            case 'm': SelectGraphicRendition(p); break;
            case 'n': DeviceStatus(P0(0)); break;
            case 'r': SetMargins(P(0), P(1, Rows)); break;
            case 's': SaveCursor(); break;
            case 'u': RestoreCursor(); break;
            case 'x': // DECREQTPARM
                int sol = P0(0);
                if (sol <= 1) SendReply($"\u001b[{sol + 2};1;1;112;112;1;0x");
                break;
        }
    }

    private void CsiWithIntermediate(char pm, IReadOnlyList<int> p, string im, char f)
    {
        int P0(int i) => i < p.Count && p[i] >= 0 ? p[i] : 0;
        switch (im)
        {
            case "!" when f == 'p':
                SoftReset();
                break;
            case "\"" when f == 'p': // DECSCL
                int level = P0(0);
                if (level >= 61) SoftReset();
                if (p.Count > 1) EightBitControls = P0(1) != 1 && level > 61;
                break;
            case "\"" when f == 'q': // DECSCA
                _attr = _attr.With(CellFlags.Protected, P0(0) == 1);
                break;
            case "$" when f == 'p': // DECRQM
                ReportMode(pm == '?', P0(0));
                break;
            case "$" when f == '}': // DECSASD
                SelectActiveDisplay(P0(0));
                break;
            case "$" when f == '~': // DECSSDT
                SelectStatusDisplayType(P0(0));
                break;
            case "$" when f == '|': // DECSCPP
                SetColumns(P0(0) == 132 ? 132 : 80);
                break;
        }
    }

    public void DcsDispatch(char pm, IReadOnlyList<int> p, string im, byte final, string data)
    {
        // DECRQSS: DCS $ q <Pt> ST
        if (im == "$" && final == (byte)'q')
        {
            string? answer = data switch
            {
                "r" => $"{_top + 1};{_bottom + 1}r",
                "\"p" => EightBitControls ? "64;0\"p" : "64;1\"p",
                "\"q" => _attr.Has(CellFlags.Protected) ? "1\"q" : "0\"q",
                "m" => (_statusActive ? StatusBuffer : this).SgrString() + "m",
                "$}" => (_statusActive ? 1 : 0) + "$}",
                "$~" => _statusType + "$~",
                _ => null,
            };
            SendReply(answer is null ? "\u001bP0$r\u001b\\" : $"\u001bP1$r{answer}\u001b\\");
        }
        // DECUDK u.a. werden ignoriert.
    }

    // =====================================================================
    // Zeichen ausgeben
    // =====================================================================

    private int LineWidth(int row) => _lines[row].Size == LineSize.Normal ? Cols : Cols / 2;

    private void PutChar(char c)
    {
        int width = LineWidth(CursorRow);
        if (_pendingWrap)
        {
            if (AutoWrap)
            {
                _lines[CursorRow].Wrapped = true;
                CursorCol = 0;
                Index();
                width = LineWidth(CursorRow);
            }
            _pendingWrap = false;
        }
        if (CursorCol >= width) CursorCol = width - 1;

        var line = _lines[CursorRow];
        if (InsertMode)
        {
            Array.Copy(line.Cells, CursorCol, line.Cells, CursorCol + 1, width - CursorCol - 1);
        }
        line.Cells[CursorCol] = new Cell(c, _attr);

        if (CursorCol == width - 1)
        {
            if (AutoWrap) _pendingWrap = true;
        }
        else
        {
            CursorCol++;
        }
        _lastPrinted = c;
    }

    private char _lastPrinted = ' ';

    private void Repeat(int n)
    {
        for (int i = 0; i < Math.Min(n, Cols * Rows); i++) PutChar(_lastPrinted);
    }

    // =====================================================================
    // Cursor-Bewegung
    // =====================================================================

    private void CarriageReturn()
    {
        CursorCol = 0;
        _pendingWrap = false;
    }

    private void Backspace()
    {
        if (_pendingWrap) { _pendingWrap = false; return; }
        if (CursorCol > 0) CursorCol--;
    }

    private void Tab(int count)
    {
        int width = LineWidth(CursorRow);
        for (int n = 0; n < count; n++)
        {
            int c = CursorCol + 1;
            while (c < width - 1 && !_tabs[c]) c++;
            CursorCol = Math.Min(c, width - 1);
        }
        _pendingWrap = false;
    }

    private void BackTab(int count)
    {
        for (int n = 0; n < count; n++)
        {
            int c = CursorCol - 1;
            while (c > 0 && !_tabs[c]) c--;
            CursorCol = Math.Max(c, 0);
        }
        _pendingWrap = false;
    }

    private void Index()
    {
        _pendingWrap = false;
        if (CursorRow == _bottom) ScrollUp(_top, _bottom);
        else if (CursorRow < Rows - 1) CursorRow++;
    }

    private void ReverseIndex()
    {
        _pendingWrap = false;
        if (CursorRow == _top) ScrollDown(_top, _bottom);
        else if (CursorRow > 0) CursorRow--;
    }

    private void CursorUp(int n)
    {
        int limit = CursorRow >= _top ? _top : 0;
        CursorRow = Math.Max(limit, CursorRow - n);
        _pendingWrap = false;
    }

    private void CursorDown(int n)
    {
        int limit = CursorRow <= _bottom ? _bottom : Rows - 1;
        CursorRow = Math.Min(limit, CursorRow + n);
        _pendingWrap = false;
    }

    private void CursorForward(int n)
    {
        CursorCol = Math.Min(LineWidth(CursorRow) - 1, CursorCol + n);
        _pendingWrap = false;
    }

    private void CursorBack(int n)
    {
        CursorCol = Math.Max(0, CursorCol - n);
        _pendingWrap = false;
    }

    private void SetCol(int col)
    {
        CursorCol = Math.Clamp(col, 0, LineWidth(CursorRow) - 1);
        _pendingWrap = false;
    }

    private void SetRowAbsolute(int row)
    {
        if (OriginMode) row = Math.Clamp(row + _top, _top, _bottom);
        CursorRow = Math.Clamp(row, 0, Rows - 1);
        _pendingWrap = false;
    }

    private void SetCursorPosition(int row, int col)
    {
        SetRowAbsolute(row);
        SetCol(col);
    }

    // =====================================================================
    // Scrollen, Einfügen, Löschen
    // =====================================================================

    private void ScrollUp(int top, int bottom)
    {
        var first = _lines[top];
        if (top == 0 && ScrollbackLimit > 0)
        {
            PushScrollback(first);
            first = new Line(Cols);
        }
        Array.Copy(_lines, top + 1, _lines, top, bottom - top);
        first.Clear(_attr);
        _lines[bottom] = first;
    }

    private void ScrollDown(int top, int bottom)
    {
        var last = _lines[bottom];
        Array.Copy(_lines, top, _lines, top + 1, bottom - top);
        last.Clear(_attr);
        _lines[top] = last;
    }

    /// <summary>Übernimmt den Bildschirm bis zur letzten nicht leeren Zeile in den Scrollback.</summary>
    private void SaveScreenToScrollback()
    {
        if (!ScrollbackOnErase || ScrollbackLimit <= 0) return;
        int last = Rows - 1;
        while (last >= 0 && IsBlank(_lines[last])) last--;
        for (int r = 0; r <= last; r++) PushScrollback(_lines[r].Clone());
    }

    private static bool IsBlank(Line l)
    {
        foreach (var c in l.Cells)
            if (c.Ch != ' ' || c.Attr.Bg != CellAttr.DefaultColor || (c.Attr.Flags & CellFlags.Reverse) != 0) return false;
        return true;
    }

    private void PushScrollback(Line l)
    {
        if (ScrollbackLimit <= 0) return;
        _scrollback.Add(l);
        if (_scrollback.Count > ScrollbackLimit)
        {
            int remove = _scrollback.Count - ScrollbackLimit;
            _scrollback.RemoveRange(0, remove);
            ScrollbackDropped += remove;
        }
    }

    private void InsertLines(int n)
    {
        if (CursorRow < _top || CursorRow > _bottom) return;
        n = Math.Min(n, _bottom - CursorRow + 1);
        for (int i = 0; i < n; i++) ScrollDown(CursorRow, _bottom);
        CursorCol = 0;
        _pendingWrap = false;
    }

    private void DeleteLines(int n)
    {
        if (CursorRow < _top || CursorRow > _bottom) return;
        n = Math.Min(n, _bottom - CursorRow + 1);
        for (int i = 0; i < n; i++)
        {
            // Beim Löschen innerhalb des Bildschirms nicht in den Scrollback schieben
            var first = _lines[CursorRow];
            Array.Copy(_lines, CursorRow + 1, _lines, CursorRow, _bottom - CursorRow);
            first.Clear(_attr);
            _lines[_bottom] = first;
        }
        CursorCol = 0;
        _pendingWrap = false;
    }

    private void InsertChars(int n)
    {
        var cells = _lines[CursorRow].Cells;
        int width = LineWidth(CursorRow);
        n = Math.Min(n, width - CursorCol);
        Array.Copy(cells, CursorCol, cells, CursorCol + n, width - CursorCol - n);
        for (int i = 0; i < n; i++) cells[CursorCol + i] = Cell.Blank(_attr);
        _pendingWrap = false;
    }

    private void DeleteChars(int n)
    {
        var cells = _lines[CursorRow].Cells;
        int width = LineWidth(CursorRow);
        n = Math.Min(n, width - CursorCol);
        Array.Copy(cells, CursorCol + n, cells, CursorCol, width - CursorCol - n);
        for (int i = width - n; i < width; i++) cells[i] = Cell.Blank(_attr);
        _pendingWrap = false;
    }

    private void EraseChars(int n)
    {
        var cells = _lines[CursorRow].Cells;
        int end = Math.Min(Cols, CursorCol + n);
        for (int i = CursorCol; i < end; i++) cells[i] = Cell.Blank(_attr);
        _pendingWrap = false;
    }

    private void EraseCells(int row, int from, int to, bool selective)
    {
        var cells = _lines[row].Cells;
        for (int i = from; i < to; i++)
        {
            if (selective && cells[i].Attr.Has(CellFlags.Protected)) continue;
            cells[i] = Cell.Blank(_attr);
        }
    }

    private void EraseLine(int mode, bool selective)
    {
        switch (mode)
        {
            case 0: EraseCells(CursorRow, CursorCol, Cols, selective); break;
            case 1: EraseCells(CursorRow, 0, CursorCol + 1, selective); break;
            case 2: EraseCells(CursorRow, 0, Cols, selective); break;
        }
        if (mode != 1) _lines[CursorRow].Wrapped = false;
        _pendingWrap = false;
    }

    private void EraseDisplay(int mode, bool selective)
    {
        switch (mode)
        {
            case 0:
                // ESC[H ESC[J (Löschen ab Zeile 1, Spalte 1) ist der übliche Weg, eine Maske neu aufzubauen
                if (CursorRow == 0 && CursorCol == 0 && !selective) SaveScreenToScrollback();
                EraseLine(0, selective);
                for (int r = CursorRow + 1; r < Rows; r++) EraseRow(r, selective);
                break;
            case 1:
                for (int r = 0; r < CursorRow; r++) EraseRow(r, selective);
                EraseLine(1, selective);
                break;
            case 2:
                if (!selective) SaveScreenToScrollback();
                for (int r = 0; r < Rows; r++) EraseRow(r, selective);
                break;
            case 3:
                ClearScrollback();
                break;
        }
        _pendingWrap = false;
    }

    private void EraseRow(int r, bool selective)
    {
        EraseCells(r, 0, Cols, selective);
        _lines[r].Wrapped = false;
        if (!selective) _lines[r].Size = LineSize.Normal;
    }

    private void SetMargins(int top, int bottom)
    {
        top = Math.Clamp(top, 1, Rows);
        bottom = Math.Clamp(bottom, 1, Rows);
        if (top >= bottom) return;
        _top = top - 1;
        _bottom = bottom - 1;
        SetCursorPosition(0, 0);
    }

    private void SetLineSize(LineSize size)
    {
        var line = _lines[CursorRow];
        line.Size = size;
        if (size != LineSize.Normal)
        {
            int half = Cols / 2;
            for (int i = half; i < Cols; i++) line.Cells[i] = Cell.Blank(CellAttr.Default);
            if (CursorCol >= half) CursorCol = half - 1;
        }
    }

    private void AlignmentTest()
    {
        _top = 0;
        _bottom = Rows - 1;
        for (int r = 0; r < Rows; r++)
        {
            var l = _lines[r];
            l.Size = LineSize.Normal;
            l.Wrapped = false;
            for (int c = 0; c < Cols; c++) l.Cells[c] = new Cell('E', CellAttr.Default);
        }
        CursorRow = 0;
        CursorCol = 0;
        _pendingWrap = false;
    }

    private void ClearTabs(int mode)
    {
        if (mode == 0) _tabs[CursorCol] = false;
        else if (mode == 3) Array.Clear(_tabs);
    }

    // =====================================================================
    // Modi
    // =====================================================================

    private void SetAnsiMode(int mode, bool on)
    {
        switch (mode)
        {
            case 4: InsertMode = on; break;
            case 20: NewLineMode = on; break;
        }
    }

    private void SetDecMode(int mode, bool on)
    {
        switch (mode)
        {
            case 1: CursorKeysApplication = on; break;
            case 3: SetColumns(on ? 132 : 80); break;
            case 5: ReverseScreen = on; break;
            case 6:
                OriginMode = on;
                SetCursorPosition(0, 0);
                break;
            case 7: AutoWrap = on; _pendingWrap = false; break;
            case 25: CursorVisible = on; break;
            case 66: KeypadApplication = on; break;
            case 67: BackarrowSendsBackspace = on; break;
        }
    }

    private bool? GetDecMode(int mode) => mode switch
    {
        1 => CursorKeysApplication,
        3 => Cols == 132,
        5 => ReverseScreen,
        6 => OriginMode,
        7 => AutoWrap,
        25 => CursorVisible,
        66 => KeypadApplication,
        67 => BackarrowSendsBackspace,
        _ => null,
    };

    private void ReportMode(bool dec, int mode)
    {
        bool? state = dec ? GetDecMode(mode) : mode switch { 4 => InsertMode, 20 => NewLineMode, _ => null };
        int v = state is null ? 0 : state.Value ? 1 : 2;
        SendReply(dec ? $"\u001b[?{mode};{v}$y" : $"\u001b[{mode};{v}$y");
    }

    /// <summary>Schaltet die Spaltenzahl um (DECCOLM). Löscht den Bildschirm wie ein echtes VT420.</summary>
    public void SetColumns(int cols)
    {
        if (cols != 80 && cols != 132) return;
        SaveScreenToScrollback();
        if (cols != Cols)
        {
            Cols = cols;
            foreach (var l in _lines) l.Resize(cols);
            _tabs = DefaultTabs(cols);
            _status?.SetColumns(cols);
        }
        _top = 0;
        _bottom = Rows - 1;
        for (int r = 0; r < Rows; r++) _lines[r].Clear(CellAttr.Default);
        CursorRow = 0;
        CursorCol = 0;
        _pendingWrap = false;
        SizeChanged?.Invoke();
    }

    // =====================================================================
    // SGR
    // =====================================================================

    private void SelectGraphicRendition(IReadOnlyList<int> p)
    {
        if (p.Count == 0) { _attr = ResetAttr(); return; }
        for (int i = 0; i < p.Count; i++)
        {
            int v = p[i] < 0 ? 0 : p[i];
            switch (v)
            {
                case 0: _attr = ResetAttr(); break;
                case 1: _attr = _attr.With(CellFlags.Bold, true); break;
                case 4: _attr = _attr.With(CellFlags.Underline, true); break;
                case 5: _attr = _attr.With(CellFlags.Blink, true); break;
                case 7: _attr = _attr.With(CellFlags.Reverse, true); break;
                case 8: _attr = _attr.With(CellFlags.Invisible, true); break;
                case 22: _attr = _attr.With(CellFlags.Bold, false); break;
                case 24: _attr = _attr.With(CellFlags.Underline, false); break;
                case 25: _attr = _attr.With(CellFlags.Blink, false); break;
                case 27: _attr = _attr.With(CellFlags.Reverse, false); break;
                case 28: _attr = _attr.With(CellFlags.Invisible, false); break;
                case >= 30 and <= 37: _attr = _attr with { Fg = (byte)(v - 30) }; break;
                case 39: _attr = _attr with { Fg = CellAttr.DefaultColor }; break;
                case >= 40 and <= 47: _attr = _attr with { Bg = (byte)(v - 40) }; break;
                case 49: _attr = _attr with { Bg = CellAttr.DefaultColor }; break;
                case >= 90 and <= 97: _attr = _attr with { Fg = (byte)(v - 90 + 8) }; break;
                case >= 100 and <= 107: _attr = _attr with { Bg = (byte)(v - 100 + 8) }; break;
            }
        }
    }

    // SGR 0 setzt den Schreibschutz (DECSCA) nicht zurück
    private CellAttr ResetAttr() =>
        CellAttr.Default.With(CellFlags.Protected, _attr.Has(CellFlags.Protected));

    private string SgrString()
    {
        var parts = new List<string> { "0" };
        if (_attr.Has(CellFlags.Bold)) parts.Add("1");
        if (_attr.Has(CellFlags.Underline)) parts.Add("4");
        if (_attr.Has(CellFlags.Blink)) parts.Add("5");
        if (_attr.Has(CellFlags.Reverse)) parts.Add("7");
        if (_attr.Has(CellFlags.Invisible)) parts.Add("8");
        return string.Join(';', parts);
    }

    // =====================================================================
    // Berichte
    // =====================================================================

    private void SendPrimaryDA() =>
        // VT420 mit 132 Spalten (1), selektivem Löschen (6), nationalen Zeichensätzen (9) und Farbe (22).
        // Nur melden, was umgesetzt ist: Drucker (2), DECDLD (7), UDK (8), Technik-Zeichensatz (15),
        // horizontales Scrollen (21) und Rechteck-Operationen (28) fehlen.
        SendReply("\u001b[?64;1;6;9;22c");

    private void DeviceStatus(int code)
    {
        switch (code)
        {
            case 5: SendReply("\u001b[0n"); break;
            case 6:
                int row = OriginMode ? CursorRow - _top : CursorRow;
                SendReply($"\u001b[{row + 1};{CursorCol + 1}R");
                break;
        }
    }

    private void DeviceStatusDec(int code)
    {
        switch (code)
        {
            case 6:
                int row = OriginMode ? CursorRow - _top : CursorRow;
                SendReply($"\u001b[?{row + 1};{CursorCol + 1};1R");
                break;
            case 15: SendReply("\u001b[?13n"); break;          // kein Drucker
            case 25: SendReply("\u001b[?20n"); break;          // UDK entsperrt
            case 26: SendReply("\u001b[?27;1;0;0n"); break;    // Tastatur: Nordamerika, bereit, LK401
            case 62: SendReply("\u001b[0*{"); break;           // Makrospeicher
            case 63: SendReply("\u001bP1!~0000\u001b\\"); break; // Prüfsumme
            case 75: SendReply("\u001b[?70n"); break;          // Datenintegrität ok
            case 85: SendReply("\u001b[?83n"); break;          // kein Multi-Session
        }
    }

    // =====================================================================
    // Speichern / Zurücksetzen
    // =====================================================================

    private struct SavedCursor
    {
        public int Row, Col;
        public CellAttr Attr;
        public bool OriginMode, AutoWrap, PendingWrap;
        public CharSet[] G;
        public int Gl, Gr;
    }

    private void SaveCursor()
    {
        _saved = new SavedCursor
        {
            Row = CursorRow, Col = CursorCol, Attr = _attr,
            OriginMode = OriginMode, AutoWrap = AutoWrap, PendingWrap = _pendingWrap,
            G = (CharSet[])_g.Clone(), Gl = _gl, Gr = _gr,
        };
    }

    private void RestoreCursor()
    {
        if (_saved.G is null)
        {
            CursorRow = 0; CursorCol = 0; _attr = CellAttr.Default; OriginMode = false;
            DefaultCharsets();
            return;
        }
        CursorRow = Math.Clamp(_saved.Row, 0, Rows - 1);
        CursorCol = Math.Clamp(_saved.Col, 0, Cols - 1);
        _attr = _saved.Attr;
        OriginMode = _saved.OriginMode;
        AutoWrap = _saved.AutoWrap;
        _pendingWrap = _saved.PendingWrap;
        Array.Copy(_saved.G, _g, 4);
        _gl = _saved.Gl;
        _gr = _saved.Gr;
    }

    private void DefaultCharsets()
    {
        _g[0] = CharSet.Ascii;
        _g[1] = CharSet.Ascii;
        _g[2] = CharSet.DecSupplemental;
        _g[3] = CharSet.DecSupplemental;
        _gl = 0;
        _gr = 2;
        _singleShift = -1;
    }

    private void SoftReset()
    {
        CursorVisible = true;
        InsertMode = false;
        OriginMode = false;
        AutoWrap = true;
        KeypadApplication = false;
        CursorKeysApplication = false;
        _top = 0;
        _bottom = Rows - 1;
        _attr = CellAttr.Default;
        DefaultCharsets();
        _saved = default;
        _statusActive = false;
        _pendingWrap = false;
    }

    public void FullReset()
    {
        SoftReset();
        ResetStatusDisplay();
        NewLineMode = false;
        ReverseScreen = false;
        BackarrowSendsBackspace = false;
        EightBitControls = false;
        _tabs = DefaultTabs(Cols);
        SaveScreenToScrollback();
        for (int r = 0; r < Rows; r++) _lines[r].Clear(CellAttr.Default);
        CursorRow = 0;
        CursorCol = 0;
        Version++;
    }

    private static Line[] NewLines(int rows, int cols)
    {
        var a = new Line[rows];
        for (int i = 0; i < rows; i++) a[i] = new Line(cols);
        return a;
    }

    private static bool[] DefaultTabs(int cols)
    {
        var t = new bool[cols];
        for (int i = 8; i < cols; i += 8) t[i] = true;
        return t;
    }
}
