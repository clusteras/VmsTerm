using System.Media;
using System.Text;
using VmsTerm.Core.Config;
using VmsTerm.Core.Input;
using VmsTerm.Core.Net;
using VmsTerm.Core.Terminal;

namespace VmsTerm;

/// <summary>Zeichnet den Terminalinhalt, verarbeitet Tastatur, Maus-Auswahl, Kopieren/Einfügen und Scrollback.</summary>
internal sealed class TerminalControl : Control
{
    private readonly AppSettings _settings;
    private readonly VScrollBar _scrollBar = new() { Dock = DockStyle.Right };
    private readonly System.Windows.Forms.Timer _renderTimer = new() { Interval = 15 };
    private readonly System.Windows.Forms.Timer _blinkTimer = new() { Interval = 530 };

    private Palette _palette;
    private Font? _font, _fontBold;
    private int _cellW = 8, _cellH = 16, _originX, _originY;
    private bool _runsOk;
    private long _lastVersion = -1;
    private long _lastTotalLines;
    private string _lastStatus = "";
    private bool _hostStatusShown;

    /// <summary>Höhe des Streifens für die Statuszeile des Hosts (0 = nicht sichtbar).</summary>
    private int _statusStripH;
    /// <summary>Platz im Streifen zusätzlich zur Textzeile: Trennlinie und Abstand darüber und darunter.</summary>
    private const int StatusStripExtra = 7;
    private bool _blinkOn = true;
    private DateTime _lastBell;

    /// <summary>Wie viele Zeilen in den Scrollback geblättert ist (0 = unten).</summary>
    private int _scrollOffset;

    // Auswahl in absoluten Zeilen (ScrollbackDropped + Index im Gesamtpuffer)
    private bool _hasSelection, _selecting, _selBlock;
    private (long Row, int Col) _selAnchor, _selEnd;

    public VtTerminal Terminal { get; }
    public IConnection? Connection { get; set; }

    /// <summary>Statuszeile (Größe und Tastaturmodi) hat sich geändert.</summary>
    public event Action<string>? StatusChanged;

    public TerminalControl(AppSettings settings)
    {
        _settings = settings;
        _palette = Palette.For(settings.Colors);
        Terminal = new VtTerminal(80, settings.Rows, settings.ScrollbackLines)
        {
            ScrollbackOnErase = settings.ScrollbackOnErase,
            ResetAttributesAtPrompt = settings.ResetAttributesAtPrompt,
        };

        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Cursor = Cursors.IBeam;
        BackColor = _palette.Background;

        Controls.Add(_scrollBar);
        _scrollBar.Scroll += (_, e) => OnScrollBar(e.NewValue);

        Terminal.Bell += () => BeginInvokeSafe(Beep);
        Terminal.SizeChanged += () => BeginInvokeSafe(() =>
        {
            Refit();
            Connection?.Resize(Terminal.Cols, Terminal.Rows);
            Invalidate();
        });
        Terminal.Reply += bytes => Connection?.Send(bytes);

        _renderTimer.Tick += (_, _) => OnRenderTick();
        _blinkTimer.Tick += (_, _) => { _blinkOn = !_blinkOn; Invalidate(); };
        _renderTimer.Start();
        _blinkTimer.Start();
    }

    // =====================================================================
    // Daten vom Host
    // =====================================================================

    /// <summary>Wird vom Empfangs-Thread aufgerufen.</summary>
    public void FeedFromHost(byte[] data, int count)
    {
        lock (Terminal.SyncRoot) Terminal.Feed(data.AsSpan(0, count));
        // Sofort zeichnen statt auf den nächsten Timer-Tick zu warten (unter Windows 16–31 ms).
        // Kommen viele Pakete hintereinander, wird nur einmal pro Durchlauf der Nachrichtenschleife gezeichnet.
        if (Interlocked.Exchange(ref _renderQueued, 1) == 0 && !BeginInvokeSafe(RenderNow))
            Volatile.Write(ref _renderQueued, 0);
    }

    private int _renderQueued;

    private void RenderNow()
    {
        Volatile.Write(ref _renderQueued, 0);
        OnRenderTick();
        Update(); // WM_PAINT sofort ausführen, nicht erst, wenn die Nachrichtenschlange leer ist
    }

    /// <summary>Lokale Meldung im Terminal anzeigen (z. B. Verbindungsstatus).</summary>
    public void ShowLocalMessage(string text)
    {
        var s = "\r\n\u001b[7m " + text + " \u001b[0m\r\n";
        lock (Terminal.SyncRoot) Terminal.Feed(Encoding.Latin1.GetBytes(s));
    }

    public void ApplySettings()
    {
        _palette = Palette.For(_settings.Colors);
        BackColor = _palette.Background;
        lock (Terminal.SyncRoot)
        {
            Terminal.ScrollbackLimit = _settings.ScrollbackLines;
            Terminal.ScrollbackOnErase = _settings.ScrollbackOnErase;
            Terminal.ResetAttributesAtPrompt = _settings.ResetAttributesAtPrompt;
            Terminal.SetRows(_settings.Rows);
        }
        _scrollOffset = 0;
        Refit();
        Connection?.Resize(Terminal.Cols, Terminal.Rows);
        Invalidate();
    }

    public void ResetTerminal()
    {
        lock (Terminal.SyncRoot) Terminal.FullReset();
        // VMS merkt vom lokalen Reset nichts und schickt den Prompt erst nach der nächsten Eingabe.
        // Bewusst wird hier kein Return gesendet: in einer Maske könnte das eine Aktion auslösen.
        if (Connection?.IsConnected == true)
            ShowLocalMessage("Terminal zurückgesetzt. Return zeigt den Prompt wieder an.");
        Invalidate();
    }

    public void ClearScrollback()
    {
        lock (Terminal.SyncRoot) Terminal.ClearScrollback();
        _scrollOffset = 0;
        _hasSelection = false;
        Invalidate();
    }

    private void OnRenderTick()
    {
        long version, total;
        int sbCount;
        bool hostStatus;
        string status;
        lock (Terminal.SyncRoot)
        {
            version = Terminal.Version;
            sbCount = Terminal.ScrollbackCount;
            hostStatus = Terminal.HostStatusLine is not null;
            total = Terminal.ScrollbackDropped + sbCount;
            status = $"{Terminal.Cols}×{Terminal.Rows}" +
                     (Terminal.KeypadApplication ? "  ·  Keypad: Anwendung" : "  ·  Keypad: Ziffern") +
                     (Terminal.CursorKeysApplication ? "  ·  Cursor: Anwendung" : "");
        }

        // Die Statuszeile des Hosts braucht unten einen eigenen Streifen
        if (hostStatus != _hostStatusShown) Refit();

        if (version != _lastVersion)
        {
            // Beim Zurückblättern die Ansicht festhalten, während neue Zeilen kommen
            if (_scrollOffset > 0 && total > _lastTotalLines)
                _scrollOffset = (int)Math.Min(sbCount, _scrollOffset + (total - _lastTotalLines));
            _lastTotalLines = total;
            _lastVersion = version;
            UpdateScrollBar(sbCount);
            Invalidate();
        }
        if (status != _lastStatus)
        {
            _lastStatus = status;
            StatusChanged?.Invoke(status);
        }
    }

    // =====================================================================
    // Layout und Schrift
    // =====================================================================

    private Rectangle TextArea => new(0, 0, Math.Max(1, ClientSize.Width - _scrollBar.Width), Math.Max(1, ClientSize.Height - _statusStripH));

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Refit();
    }

    /// <summary>Wählt die größte Schrift, bei der Spalten × Zeilen in das Fenster passen.</summary>
    public void Refit()
    {
        int cols, rows;
        lock (Terminal.SyncRoot)
        {
            cols = Terminal.Cols;
            _hostStatusShown = Terminal.HostStatusLine is not null;
            rows = Terminal.Rows;
        }
        // Die Schrift muss für Bildschirm und Statusstreifen zusammen passen
        int fitWidth = TextArea.Width;
        int fitRows = rows + (_hostStatusShown ? 1 : 0);
        int fitHeight = ClientSize.Height - (_hostStatusShown ? StatusStripExtra : 0);

        float lo = 4, hi = 160, best = 4;
        for (int i = 0; i < 14; i++)
        {
            float mid = (lo + hi) / 2;
            var (w, h) = Measure(mid);
            if (w * cols <= fitWidth && h * fitRows <= fitHeight) { best = mid; lo = mid; }
            else hi = mid;
        }

        _font?.Dispose();
        _fontBold?.Dispose();
        _font = new Font(_settings.FontFamily, best, FontStyle.Regular, GraphicsUnit.Pixel);
        _fontBold = new Font(_settings.FontFamily, best, FontStyle.Bold, GraphicsUnit.Pixel);
        (_cellW, _cellH) = Measure(best);

        // Ganze Textblöcke dürfen nur gezeichnet werden, wenn die Zeichenbreite exakt ganzzahlig ist.
        const TextFormatFlags f = TextFormatFlags.NoPadding;
        var big = new Size(int.MaxValue, int.MaxValue);
        _runsOk = TextRenderer.MeasureText("WWWWWWWWWW", _font, big, f).Width == _cellW * 10 &&
                  TextRenderer.MeasureText("WWWWWWWWWW", _fontBold, big, f).Width == _cellW * 10;

        // Der Streifen liegt über die ganze Breite unter Bildschirm und Rollbalken
        _statusStripH = _hostStatusShown ? _cellH + StatusStripExtra : 0;
        Padding = new Padding(0, 0, 0, _statusStripH); // verkürzt den angedockten Rollbalken

        var area = TextArea;
        _originX = Math.Max(0, (area.Width - cols * _cellW) / 2);
        _originY = Math.Max(0, (area.Height - rows * _cellH) / 2);
        Invalidate();
    }

    private (int W, int H) Measure(float px)
    {
        using var f = new Font(_settings.FontFamily, px, FontStyle.Regular, GraphicsUnit.Pixel);
        var s = TextRenderer.MeasureText("W", f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
        return (Math.Max(1, s.Width), Math.Max(1, f.Height));
    }

    // =====================================================================
    // Zeichnen
    // =====================================================================

    private static readonly string[] CharCache = new string[65536];
    private static string S(char c) => CharCache[c] ??= c.ToString();

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (_font is null) Refit();

        lock (Terminal.SyncRoot)
        {
            var t = Terminal;
            Color defBg = t.ReverseScreen ? _palette.Foreground : _palette.Background;
            g.Clear(defBg);

            int sb = t.ScrollbackCount;
            long baseAbs = t.ScrollbackDropped + sb;
            for (int vr = 0; vr < t.Rows; vr++)
            {
                int idx = vr - _scrollOffset;
                if (idx < -sb) continue;
                var line = t.GetLine(idx);
                DrawLine(g, line, _originY + vr * _cellH, baseAbs + idx, defBg);
            }

            // Statuszeile des Hosts: bleibt beim Zurückblättern stehen und gehört nicht zur Auswahl
            if (_statusStripH > 0 && t.HostStatusLine is { } statusLine)
            {
                int top = ClientSize.Height - _statusStripH;
                using (var b = new SolidBrush(defBg)) g.FillRectangle(b, 0, top, ClientSize.Width, _statusStripH);
                using (var p = new Pen(t.ReverseScreen ? _palette.Background : _palette.Foreground))
                    g.DrawLine(p, 0, top, ClientSize.Width, top);
                DrawLine(g, statusLine, top + 4, -1, defBg);
            }

            if (_scrollOffset == 0 && t.CursorVisible)
                DrawCursor(g, t);
        }
    }

    private void ResolveColors(CellAttr a, bool selected, out Color fg, out Color bg)
    {
        bool rs = Terminal.ReverseScreen;
        fg = a.Fg == CellAttr.DefaultColor
            ? (a.Has(CellFlags.Bold) ? _palette.BoldForeground : _palette.Foreground)
            : _palette.Ansi[a.Has(CellFlags.Bold) && a.Fg < 8 ? a.Fg + 8 : a.Fg];
        bg = a.Bg == CellAttr.DefaultColor ? _palette.Background : _palette.Ansi[a.Bg];
        bool plain = a.Fg == CellAttr.DefaultColor && a.Bg == CellAttr.DefaultColor;
        bool blinkAsColor = false;

        var hl = _settings.Highlights;
        if (hl.Enabled && plain)
        {
            // Attribute farbig: Invers wird dabei schon aufgelöst
            int f = fg.ToArgb() & 0xFFFFFF, b = bg.ToArgb() & 0xFFFFFF;
            blinkAsColor = hl.Apply(a.Flags, ref f, ref b);
            fg = Color.FromArgb(f | unchecked((int)0xFF000000));
            bg = Color.FromArgb(b | unchecked((int)0xFF000000));
            if (rs) (fg, bg) = (bg, fg);
        }
        else
        {
            if (rs && plain) (fg, bg) = (bg, fg);
            if (a.Has(CellFlags.Reverse)) (fg, bg) = (bg, fg);
        }
        if (selected) (fg, bg) = (bg, fg);
        if (a.Has(CellFlags.Invisible) || (a.Has(CellFlags.Blink) && !blinkAsColor && !_blinkOn)) fg = bg;
    }

    private void DrawLine(Graphics g, Line line, int y, long absRow, Color defBg)
    {
        int cols = Math.Min(line.Cells.Length, Terminal.Cols);
        bool wide = line.Size != LineSize.Normal;
        if (wide) cols = Math.Min(cols, Terminal.Cols / 2);
        int cw = wide ? _cellW * 2 : _cellW;

        // 1. Hintergründe
        for (int c = 0; c < cols; c++)
        {
            ResolveColors(line.Cells[c].Attr, IsSelected(absRow, c), out _, out var bg);
            if (bg != defBg)
                using (var b = new SolidBrush(bg)) g.FillRectangle(b, _originX + c * cw, y, cw, _cellH);
        }

        // 2. Zeichen
        if (wide)
        {
            DrawWideLine(g, line, cols, y, absRow);
            return;
        }

        var run = new StringBuilder();
        int runStart = 0;
        Color runFg = Color.Empty;
        CellFlags runFlags = CellFlags.None;

        void Flush()
        {
            if (run.Length == 0) return;
            var font = (runFlags & CellFlags.Bold) != 0 ? _fontBold! : _font!;
            TextRenderer.DrawText(g, run.ToString(), font, new Point(_originX + runStart * _cellW, y), runFg,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                TextFormatFlags.PreserveGraphicsClipping);
            run.Clear();
        }

        for (int c = 0; c < cols; c++)
        {
            var cell = line.Cells[c];
            ResolveColors(cell.Attr, IsSelected(absRow, c), out var fg, out var bg);
            var flags = cell.Attr.Flags & CellFlags.Bold;

            if (cell.Attr.Has(CellFlags.Underline) && fg != bg)
                using (var p = new Pen(fg)) g.DrawLine(p, _originX + c * _cellW, y + _cellH - 2, _originX + (c + 1) * _cellW - 1, y + _cellH - 2);

            bool drawable = cell.Ch != ' ' && fg != bg;
            bool special = drawable && LineGraphics.IsGraphic(cell.Ch);

            if (!drawable || special || !_runsOk || fg != runFg || flags != runFlags)
                Flush();

            if (!drawable) continue;
            if (special)
            {
                LineGraphics.Draw(g, cell.Ch, new Rectangle(_originX + c * _cellW, y, _cellW, _cellH), fg);
                continue;
            }
            if (run.Length == 0) { runStart = c; runFg = fg; runFlags = flags; }
            run.Append(cell.Ch);
            if (!_runsOk) Flush();
        }
        Flush();
    }

    private void DrawWideLine(Graphics g, Line line, int cols, int y, long absRow)
    {
        var state = g.Save();
        g.SetClip(new Rectangle(_originX, y, cols * _cellW * 2, _cellH));
        float sy = line.Size == LineSize.DoubleWidth ? 1f : 2f;
        float oy = line.Size == LineSize.DoubleHeightBottom ? y - _cellH : y;
        g.TranslateTransform(_originX, oy);
        g.ScaleTransform(2f, sy);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        for (int c = 0; c < cols; c++)
        {
            var cell = line.Cells[c];
            if (cell.Ch == ' ') continue;
            ResolveColors(cell.Attr, IsSelected(absRow, c), out var fg, out var bg);
            if (fg == bg) continue;
            using var b = new SolidBrush(fg);
            var font = cell.Attr.Has(CellFlags.Bold) ? _fontBold! : _font!;
            g.DrawString(S(cell.Ch), font, b, c * _cellW, 0, StringFormat.GenericTypographic);
        }
        g.Restore(state);
    }

    private void DrawCursor(Graphics g, VtTerminal t)
    {
        bool blinkHidden = _settings.BlinkingCursor && Focused && !_blinkOn;
        if (blinkHidden) return;
        var line = t.ScreenLine(t.CursorRow);
        int cw = line.Size == LineSize.Normal ? _cellW : _cellW * 2;
        int col = Math.Min(t.CursorCol, line.Cells.Length - 1);
        var rect = new Rectangle(_originX + col * cw, _originY + t.CursorRow * _cellH, cw, _cellH);
        var cell = line.Cells[col];
        ResolveColors(cell.Attr, false, out var fg, out var bg);

        if (_settings.Highlights is { Enabled: true, CursorColor: { } cc })
        {
            // Eigene Cursorfarbe: Block in dieser Farbe, das Zeichen darin in der Hintergrundfarbe des Schemas
            fg = Color.FromArgb(cc | unchecked((int)0xFF000000));
            bg = _palette.Background;
        }

        if (Focused)
        {
            using (var b = new SolidBrush(fg)) g.FillRectangle(b, rect);
            if (cell.Ch != ' ' && line.Size == LineSize.Normal)
            {
                if (LineGraphics.IsGraphic(cell.Ch)) LineGraphics.Draw(g, cell.Ch, rect, bg);
                else TextRenderer.DrawText(g, S(cell.Ch), cell.Attr.Has(CellFlags.Bold) ? _fontBold! : _font!,
                    rect.Location, bg, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
        else
        {
            using var p = new Pen(fg);
            g.DrawRectangle(p, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
        }
    }

    // =====================================================================
    // Scrollback
    // =====================================================================

    private void UpdateScrollBar(int sbCount)
    {
        int rows = Terminal.Rows;
        _scrollOffset = Math.Clamp(_scrollOffset, 0, sbCount);
        _scrollBar.Minimum = 0;
        _scrollBar.LargeChange = rows;
        _scrollBar.SmallChange = 1;
        _scrollBar.Maximum = sbCount + rows - 1;
        _scrollBar.Value = Math.Clamp(sbCount - _scrollOffset, 0, Math.Max(0, sbCount));
        _scrollBar.Enabled = sbCount > 0;
    }

    private void OnScrollBar(int value)
    {
        // Im Scroll-Ereignis enthält Value noch den alten Wert, daher NewValue verwenden
        int sb;
        lock (Terminal.SyncRoot) sb = Terminal.ScrollbackCount;
        _scrollOffset = Math.Clamp(sb - value, 0, sb);
        Invalidate();
    }

    private void ScrollBy(int lines)
    {
        int sb;
        lock (Terminal.SyncRoot) sb = Terminal.ScrollbackCount;
        _scrollOffset = Math.Clamp(_scrollOffset + lines, 0, sb);
        UpdateScrollBar(sb);
        Invalidate();
    }

    private void ScrollToBottom()
    {
        if (_scrollOffset == 0) return;
        _scrollOffset = 0;
        int sb;
        lock (Terminal.SyncRoot) sb = Terminal.ScrollbackCount;
        UpdateScrollBar(sb);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollBy(e.Delta / 120 * 3);
    }

    // =====================================================================
    // Tastatur
    // =====================================================================

    protected override bool IsInputKey(Keys keyData) => true;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (msg.Msg is KeyNames.WM_KEYDOWN or KeyNames.WM_SYSKEYDOWN && HandleKeyDown(ref msg, keyData))
            return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message m)
    {
        // Alt+Buchstabe erzeugt WM_SYSCHAR. Ohne Menü würde Windows nur piepen bzw. das Systemmenü öffnen.
        if (m.Msg == KeyNames.WM_SYSCHAR) return;
        base.WndProc(ref m);
    }

    private bool HandleKeyDown(ref Message msg, Keys keyData)
    {
        var name = KeyNames.FromMessage(ref msg, keyData);
        if (name is null) return false;
        var code = keyData & Keys.KeyCode;
        bool ctrl = (keyData & Keys.Control) != 0, shift = (keyData & Keys.Shift) != 0, alt = (keyData & Keys.Alt) != 0;

        // Esc bricht ein laufendes Einfügen ab und geht dann nicht an den Host
        if (code == Keys.Escape && !ctrl && !shift && !alt && _pasteCts is not null) { CancelPaste(); return true; }

        // 1. Belegung der VMS-Tasten hat Vorrang
        if (_settings.KeyMap.TryGet(name, out var vt))
        {
            string seq;
            lock (Terminal.SyncRoot) seq = KeyEncoder.Encode(vt, Terminal);
            SendString(seq);
            return true;
        }

        // 2. Programmfunktionen
        if (ctrl && shift && !alt && code == Keys.C) { CopySelection(); return true; }
        if ((ctrl && shift && !alt && code == Keys.V) || (shift && !ctrl && !alt && code == Keys.Insert)) { Paste(); return true; }
        if (shift && !ctrl && !alt && code == Keys.PageUp) { ScrollBy(Terminal.Rows - 1); return true; }
        if (shift && !ctrl && !alt && code == Keys.PageDown) { ScrollBy(-(Terminal.Rows - 1)); return true; }
        if (ctrl && shift && !alt && code == Keys.Up) { ScrollBy(1); return true; }
        if (ctrl && shift && !alt && code == Keys.Down) { ScrollBy(-1); return true; }

        // 3. Tasten mit festem VT-Verhalten
        bool altGr = ctrl && alt;
        if (!altGr)
        {
            switch (code)
            {
                case Keys.Back:
                    bool bs;
                    lock (Terminal.SyncRoot) bs = Terminal.BackarrowSendsBackspace;
                    if (ctrl) bs = !bs;
                    SendString(bs ? "\b" : "\u007f");
                    return true;
                case Keys.Return:
                    bool lnm;
                    lock (Terminal.SyncRoot) lnm = Terminal.NewLineMode;
                    SendString(lnm ? "\r\n" : "\r");
                    return true;
                case Keys.Escape:
                    SendString("\u001b");
                    return true;
                case Keys.Tab:
                    SendString("\t");
                    return true;
                case Keys.Space when ctrl:
                    SendString("\0");
                    return true;
                case Keys.D2 when ctrl && shift:  // Strg+@
                    SendString("\0");
                    return true;
            }
        }
        return false; // Zeichen kommt über WM_CHAR → OnKeyPress
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        char c = e.KeyChar;
        int b = CharSets.EncodeOutgoing(c);
        if (b < 0) { Beep(); e.Handled = true; return; }
        if (b is 3 or 25) CancelPaste(); // Strg+C und Strg+Y brechen auch ein laufendes Einfügen ab
        SendBytes(new[] { (byte)b });
        e.Handled = true;
    }

    private void SendString(string s) => SendBytes(Encoding.Latin1.GetBytes(s));

    private void SendBytes(byte[] data)
    {
        ScrollToBottom();
        if (_hasSelection && !_selecting) { _hasSelection = false; Invalidate(); }
        _blinkOn = true;
        Connection?.Send(data);
    }

    // =====================================================================
    // Maus, Auswahl, Zwischenablage
    // =====================================================================

    private (long Row, int Col) HitTest(Point p, bool clampToText = true)
    {
        int vr = (p.Y - _originY) / Math.Max(1, _cellH);
        if (p.Y < _originY) vr = -1;
        lock (Terminal.SyncRoot)
        {
            var t = Terminal;
            vr = Math.Clamp(vr, 0, t.Rows - 1);
            int idx = vr - _scrollOffset;
            long abs = t.ScrollbackDropped + t.ScrollbackCount + idx;
            var line = idx >= -t.ScrollbackCount ? t.GetLine(idx) : null;
            int cw = line is { Size: not LineSize.Normal } ? _cellW * 2 : _cellW;
            int col = (p.X - _originX + cw / 2) / Math.Max(1, cw);
            int max = line is { Size: not LineSize.Normal } ? t.Cols / 2 : t.Cols;
            return (abs, clampToText ? Math.Clamp(col, 0, max) : col);
        }
    }

    private bool IsSelected(long absRow, int col)
    {
        if (!_hasSelection) return false;
        var (a, b) = Ordered();
        if (absRow < a.Row || absRow > b.Row) return false;
        if (_selBlock)
        {
            int c1 = Math.Min(_selAnchor.Col, _selEnd.Col), c2 = Math.Max(_selAnchor.Col, _selEnd.Col);
            return col >= c1 && col < c2;
        }
        if (a.Row == b.Row) return col >= a.Col && col < b.Col;
        if (absRow == a.Row) return col >= a.Col;
        if (absRow == b.Row) return col < b.Col;
        return true;
    }

    private ((long Row, int Col) A, (long Row, int Col) B) Ordered() =>
        _selAnchor.Row < _selEnd.Row || (_selAnchor.Row == _selEnd.Row && _selAnchor.Col <= _selEnd.Col)
            ? (_selAnchor, _selEnd)
            : (_selEnd, _selAnchor);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();

        if (e.Button == MouseButtons.Left)
        {
            if (e.Y >= ClientSize.Height - _statusStripH) return; // Statuszeile ist nicht markierbar
            var hit = HitTest(e.Location);
            if (e.Clicks == 2) { SelectWord(hit); return; }
            if (e.Clicks >= 3) { SelectLine(hit.Row); return; }
            if ((ModifierKeys & Keys.Shift) != 0 && _hasSelection)
            {
                _selEnd = hit;
            }
            else
            {
                _selAnchor = _selEnd = hit;
                _selBlock = (ModifierKeys & Keys.Alt) != 0;
            }
            _selecting = true;
            _hasSelection = true;
            Capture = true;
            Invalidate();
        }
        else if (e.Button == MouseButtons.Right && (ModifierKeys & Keys.Control) != 0)
        {
            ShowContextMenu(e.Location);
        }
        else if (e.Button == MouseButtons.Right && _settings.RightClickPastes)
        {
            Paste();
        }
        else if (e.Button == MouseButtons.Right)
        {
            ShowContextMenu(e.Location);
        }
        else if (e.Button == MouseButtons.Middle)
        {
            Paste();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_selecting) return;
        if (e.Y < 0) ScrollBy(1);
        else if (e.Y > ClientSize.Height - _statusStripH) ScrollBy(-1);
        var hit = HitTest(e.Location);
        if (hit != _selEnd) { _selEnd = hit; Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_selecting) return;
        _selecting = false;
        Capture = false;
        if (_selAnchor == _selEnd) { _hasSelection = false; Invalidate(); return; }
        if (_settings.CopyOnSelect) CopySelection();
    }

    private void SelectWord((long Row, int Col) hit)
    {
        var line = LineByAbs(hit.Row);
        if (line is null) return;
        int n = line.Cells.Length;
        int c = Math.Min(hit.Col, n - 1);
        static bool W(char ch) => char.IsLetterOrDigit(ch) || ch is '_' or '$' or '-' or '.' or ':' or '[' or ']' or ';';
        if (!W(line.Cells[c].Ch)) return;
        int s = c, e = c;
        while (s > 0 && W(line.Cells[s - 1].Ch)) s--;
        while (e < n - 1 && W(line.Cells[e + 1].Ch)) e++;
        _selAnchor = (hit.Row, s);
        _selEnd = (hit.Row, e + 1);
        _selBlock = false;
        _hasSelection = true;
        _selecting = false;
        if (_settings.CopyOnSelect) CopySelection();
        Invalidate();
    }

    private void SelectLine(long row)
    {
        _selAnchor = (row, 0);
        _selEnd = (row, Terminal.Cols);
        _selBlock = false;
        _hasSelection = true;
        _selecting = false;
        if (_settings.CopyOnSelect) CopySelection();
        Invalidate();
    }

    public void SelectAll()
    {
        lock (Terminal.SyncRoot)
        {
            var t = Terminal;
            _selAnchor = (t.ScrollbackDropped, 0);
            _selEnd = (t.ScrollbackDropped + t.ScrollbackCount + t.Rows - 1, t.Cols);
        }
        _selBlock = false;
        _hasSelection = true;
        Invalidate();
    }

    private Line? LineByAbs(long abs)
    {
        lock (Terminal.SyncRoot)
        {
            var t = Terminal;
            long idx = abs - t.ScrollbackDropped - t.ScrollbackCount;
            if (idx < -t.ScrollbackCount || idx >= t.Rows) return null;
            return t.GetLine((int)idx);
        }
    }

    public string GetSelectionText()
    {
        if (!_hasSelection) return string.Empty;
        var (a, b) = Ordered();
        var sb = new StringBuilder();
        lock (Terminal.SyncRoot)
        {
            for (long r = a.Row; r <= b.Row; r++)
            {
                var line = LineByAbs(r);
                if (line is null) continue;
                int n = line.Cells.Length;
                int from, to;
                if (_selBlock)
                {
                    from = Math.Min(_selAnchor.Col, _selEnd.Col);
                    to = Math.Max(_selAnchor.Col, _selEnd.Col);
                }
                else
                {
                    from = r == a.Row ? a.Col : 0;
                    to = r == b.Row ? b.Col : n;
                }
                from = Math.Clamp(from, 0, n);
                to = Math.Clamp(to, 0, n);
                var text = line.GetText(from, to);
                bool joinWithNext = !_selBlock && line.Wrapped && r < b.Row && to == n;
                sb.Append(joinWithNext ? text : text.TrimEnd());
                if (r < b.Row && !joinWithNext) sb.Append("\r\n");
            }
        }
        return sb.ToString();
    }

    public void CopySelection()
    {
        var text = GetSelectionText();
        if (text.Length == 0) return;
        try { Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.ExternalException) { /* Zwischenablage gerade belegt */ }
    }

    /// <summary>Gesetzt, solange Text eingefügt wird.</summary>
    private CancellationTokenSource? _pasteCts;

    private void CancelPaste()
    {
        _pasteCts?.Cancel();
        _pasteCts = null;
    }

    public async void Paste()
    {
        string text;
        try { text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
        catch (System.Runtime.InteropServices.ExternalException) { return; }
        if (text.Length == 0 || Connection is not { } conn) return;

        text = text.Replace("\r\n", "\r").Replace('\n', '\r');
        var bytes = new List<byte>(text.Length);
        foreach (var ch in text)
        {
            int b = CharSets.EncodeOutgoing(ch);
            if (b >= 0) bytes.Add((byte)b);
            else bytes.Add((byte)'?');
        }

        CancelPaste();
        var cts = _pasteCts = new CancellationTokenSource();
        ScrollToBottom();
        int chunk = Math.Max(1, _settings.PasteChunkSize);
        var data = bytes.ToArray();
        // Endet auch beim Trennen: der Rest darf nicht in einer neuen Sitzung landen
        for (int i = 0; i < data.Length && !cts.IsCancellationRequested && ReferenceEquals(Connection, conn); i += chunk)
        {
            conn.Send(data.AsSpan(i, Math.Min(chunk, data.Length - i)));
            if (_settings.PasteDelayMs > 0 && i + chunk < data.Length)
            {
                try { await Task.Delay(_settings.PasteDelayMs, cts.Token); }
                catch (TaskCanceledException) { return; }
            }
        }
        if (ReferenceEquals(_pasteCts, cts)) _pasteCts = null;
    }

    private void ShowContextMenu(Point p)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Kopieren", null, (_, _) => CopySelection()).Enabled = _hasSelection;
        menu.Items.Add("Einfügen", null, (_, _) => Paste());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Alles markieren", null, (_, _) => SelectAll());
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(this, p);
    }

    // =====================================================================
    // Sonstiges
    // =====================================================================

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); _blinkOn = true; Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    private void Beep()
    {
        if ((DateTime.Now - _lastBell).TotalMilliseconds < 200) return;
        _lastBell = DateTime.Now;
        SystemSounds.Beep.Play();
    }

    private bool BeginInvokeSafe(Action a)
    {
        if (IsDisposed || !IsHandleCreated) return false;
        try { BeginInvoke(a); return true; }
        catch (InvalidOperationException) { return false; /* Fenster wird geschlossen */ }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _renderTimer.Dispose();
            _blinkTimer.Dispose();
            _font?.Dispose();
            _fontBold?.Dispose();
        }
        base.Dispose(disposing);
    }
}
