using VmsTerm.Core.Config;
using VmsTerm.Core.Terminal;

namespace VmsTerm;

internal sealed class SettingsDialog : Form
{
    private readonly ComboBox _font = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly ComboBox _colors = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly NumericUpDown _rows = new() { Minimum = 6, Maximum = 72, Width = 70 };
    private readonly NumericUpDown _scrollback = new() { Minimum = 0, Maximum = 100000, Increment = 1000, Width = 90 };
    private readonly NumericUpDown _pasteDelay = new() { Minimum = 0, Maximum = 1000, Width = 70 };
    private readonly CheckBox _blink = new() { Text = "Cursor blinkt", AutoSize = true };
    private readonly CheckBox _keepErased = new() { Text = "Gelöschte Bildschirme im Scrollback behalten", AutoSize = true };
    private readonly CheckBox _resetAtPrompt = new() { Text = "Prompt nach Masken normal darstellen", AutoSize = true };
    private readonly CheckBox _copyOnSelect = new() { Text = "Markierten Text sofort kopieren", AutoSize = true };
    private readonly CheckBox _rightPaste = new() { Text = "Rechtsklick fügt ein (Strg+Rechtsklick = Menü)", AutoSize = true };
    private readonly AppSettings _s;
    private readonly Panel _preview = new() { Width = 360, Height = 132, BorderStyle = BorderStyle.FixedSingle };
    private readonly Highlights _hl;
    private readonly CheckBox _hlEnabled = new() { Text = "VT-Attribute farbig darstellen", AutoSize = true };
    private readonly List<(CheckBox Box, Button Swatch, Func<string?> Get, Action<string?> Set)> _hlRows = new();

    private ColorScheme SelectedScheme => Palette.All[Math.Max(0, _colors.SelectedIndex)];

    /// <summary>Vorschau: eine kleine Maske mit allen Attributen und die 16 ANSI-Farben des gewählten Schemas.</summary>
    private void PaintPreview(object? sender, PaintEventArgs e)
    {
        var pal = Palette.For(SelectedScheme);
        var g = e.Graphics;
        var area = _preview.ClientRectangle;
        g.Clear(pal.Background);
        using var font = new Font(_font.SelectedItem as string ?? "Consolas", 10f);
        using var bold = new Font(font, FontStyle.Bold);
        int lh = font.Height + 2;
        int cw = TextRenderer.MeasureText(g, "W", font, Size.Empty, TextFormatFlags.NoPadding).Width;

        int x = 6, y = 4;
        void Seg(string text, CellFlags flags)
        {
            int fg = (flags.HasFlag(CellFlags.Bold) ? pal.BoldForeground : pal.Foreground).ToArgb() & 0xFFFFFF;
            int bg = pal.Background.ToArgb() & 0xFFFFFF;
            if (_hlEnabled.Checked) _hl.Apply(flags, ref fg, ref bg);
            else if (flags.HasFlag(CellFlags.Reverse)) (fg, bg) = (bg, fg);
            var fc = Color.FromArgb(fg | unchecked((int)0xFF000000));
            var bc = Color.FromArgb(bg | unchecked((int)0xFF000000));
            int w = cw * text.Length;
            if (bc != pal.Background) using (var b = new SolidBrush(bc)) g.FillRectangle(b, x, y, w, lh - 2);
            TextRenderer.DrawText(g, text, flags.HasFlag(CellFlags.Bold) ? bold : font, new Point(x, y), fc,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            if (flags.HasFlag(CellFlags.Underline)) using (var pen = new Pen(fc)) g.DrawLine(pen, x, y + lh - 4, x + w - 1, y + lh - 4);
            x += w;
        }
        void Next() { x = 6; y += lh; }

        Seg("FIRMA", CellFlags.Bold); Seg("  Hauptfunktionen  ", CellFlags.None); Seg("Auswahl", CellFlags.Reverse); Next();
        Seg("Los-Nr: ", CellFlags.None); Seg("L", CellFlags.Reverse); Seg("234567", CellFlags.Bold | CellFlags.Reverse);
        Seg("  AFO: ", CellFlags.None); Seg("390", CellFlags.Reverse); Next();
        Seg("Kennzeichen", CellFlags.Underline); Seg("  Ende ----> ", CellFlags.None); Seg("8", CellFlags.Bold); Seg(" ", CellFlags.None);
        var cursor = _hlEnabled.Checked && _hl.CursorColor is { } cc ? Color.FromArgb(cc | unchecked((int)0xFF000000)) : pal.Foreground;
        using (var cb = new SolidBrush(cursor)) g.FillRectangle(cb, x, y, cw, lh - 2);
        Next();

        int sw = Math.Max(6, (area.Width - 12) / 16), sh = Math.Max(6, area.Height - y - 8);
        for (int i = 0; i < 16; i++)
        {
            using var b = new SolidBrush(pal.Ansi[i]);
            g.FillRectangle(b, new Rectangle(6 + i * sw, y + 2, sw - 2, sh));
        }
    }

    /// <summary>Gruppe „Hervorhebungen“: pro Attribut eine Farbe, die sich einzeln abschalten lässt.</summary>
    private GroupBox BuildHighlights()
    {
        var box = new GroupBox { Text = "Hervorhebungen", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(10) };
        var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        t.Controls.Add(_hlEnabled);
        t.SetColumnSpan(_hlEnabled, 2);

        void AddRow(string label, Func<string?> get, Action<string?> set)
        {
            var cb = new CheckBox { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Checked = get() is not null };
            var sw = new Button { Width = 56, Height = 24, FlatStyle = FlatStyle.Flat, Text = "" };
            sw.FlatAppearance.BorderColor = SystemColors.ControlDark;
            var row = (cb, sw, get, set);
            _hlRows.Add(row);
            sw.Click += (_, _) =>
            {
                using var dlg = new ColorDialog { FullOpen = true, AnyColor = true };
                if (Highlights.ParseColor(get()) is { } cur) dlg.Color = Color.FromArgb(cur | unchecked((int)0xFF000000));
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                set(Highlights.FormatColor(dlg.Color.ToArgb()));
                cb.Checked = true;
                UpdateHighlightControls();
            };
            cb.CheckedChanged += (_, _) =>
            {
                // Abhaken entfernt die Farbe; Anhaken ohne Farbe öffnet die Auswahl
                if (!cb.Checked) set(null);
                else if (get() is null) { sw.PerformClick(); if (get() is null) cb.Checked = false; }
                UpdateHighlightControls();
            };
            t.Controls.Add(cb);
            t.Controls.Add(sw);
        }
        AddRow("Fett (Schrift)", () => _hl.Bold, v => _hl.Bold = v);
        AddRow("Unterstrichen (Schrift)", () => _hl.Underline, v => _hl.Underline = v);
        AddRow("Blinkend (Schrift, blinkt dann nicht)", () => _hl.Blink, v => _hl.Blink = v);
        AddRow("Invers (Feld)", () => _hl.Reverse, v => _hl.Reverse = v);
        AddRow("Fett und invers (Feld)", () => _hl.BoldReverse, v => _hl.BoldReverse = v);
        AddRow("Cursor", () => _hl.Cursor, v => _hl.Cursor = v);

        var preset = new Button { Text = "Vorgabe: Gelb, Grün, helle Felder", AutoSize = true };
        preset.Click += (_, _) =>
        {
            var p = Highlights.CreatePreset();
            _hl.Bold = p.Bold; _hl.Underline = p.Underline; _hl.Blink = p.Blink;
            _hl.Reverse = p.Reverse; _hl.BoldReverse = p.BoldReverse; _hl.Cursor = p.Cursor;
            _hlEnabled.Checked = true;
            foreach (var r in _hlRows) r.Box.Checked = r.Get() is not null;
            UpdateHighlightControls();
        };
        t.Controls.Add(preset);
        t.SetColumnSpan(preset, 2);

        var note = new Label
        {
            AutoSize = true, MaximumSize = new Size(330, 0), ForeColor = SystemColors.GrayText,
            Text = "Gilt für Text ohne eigene Farbe vom Host. Nicht angehakte Attribute erscheinen wie gewohnt.",
        };
        t.Controls.Add(note);
        t.SetColumnSpan(note, 2);

        _hlEnabled.Checked = _hl.Enabled;
        _hlEnabled.CheckedChanged += (_, _) => UpdateHighlightControls();
        box.Controls.Add(t);
        UpdateHighlightControls();
        return box;
    }

    private void UpdateHighlightControls()
    {
        foreach (var (box, swatch, get, _) in _hlRows)
        {
            box.Enabled = _hlEnabled.Checked;
            var c = Highlights.ParseColor(get());
            swatch.Enabled = _hlEnabled.Checked;
            swatch.BackColor = c is { } v ? Color.FromArgb(v | unchecked((int)0xFF000000)) : SystemColors.Control;
        }
        _preview.Invalidate();
    }

    private static readonly string[] MonoFonts =
        { "Consolas", "Cascadia Mono", "Cascadia Code", "Lucida Console", "Courier New", "DejaVu Sans Mono", "Source Code Pro" };

    public SettingsDialog(AppSettings s)
    {
        _s = s;
        _hl = s.Highlights.Clone();
        Text = "Darstellung und Verhalten";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var installed = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var f in MonoFonts.Where(installed.Contains)) _font.Items.Add(f);
        if (!_font.Items.Contains(s.FontFamily)) _font.Items.Add(s.FontFamily);
        _font.SelectedItem = s.FontFamily;

        foreach (var c in Palette.All) _colors.Items.Add(Palette.DisplayName(c));
        _colors.SelectedIndex = Math.Max(0, Palette.All.ToList().IndexOf(s.Colors));
        _colors.SelectedIndexChanged += (_, _) => _preview.Invalidate();
        _preview.Paint += PaintPreview;
        _font.SelectedIndexChanged += (_, _) => _preview.Invalidate();

        _rows.Value = s.Rows;
        _scrollback.Value = s.ScrollbackLines;
        _pasteDelay.Value = Math.Clamp(s.PasteDelayMs, 0, 1000);
        _blink.Checked = s.BlinkingCursor;
        _keepErased.Checked = s.ScrollbackOnErase;
        _resetAtPrompt.Checked = s.ResetAttributesAtPrompt;
        _copyOnSelect.Checked = s.CopyOnSelect;
        _rightPaste.Checked = s.RightClickPastes;

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        void Row(string label, Control c)
        {
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left });
            grid.Controls.Add(c);
        }
        void Full(Control c) { grid.Controls.Add(c); grid.SetColumnSpan(c, 2); }

        Row("Schriftart:", _font);
        Row("Farben:", _colors);
        Row("", _preview);
        Row("Zeilen:", _rows);
        Row("Scrollback (Zeilen):", _scrollback);
        Row("Pause beim Einfügen (ms):", _pasteDelay);
        Full(_keepErased);
        Full(_resetAtPrompt);
        Full(_blink);
        Full(_copyOnSelect);
        Full(_rightPaste);

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange(new Control[] { cancel, ok });

        // Links die allgemeinen Einstellungen, rechts die Hervorhebungen, unten die Knöpfe
        var outer = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        outer.Controls.Add(grid, 0, 0);
        var hl = BuildHighlights();
        hl.Margin = new Padding(16, 0, 0, 0);
        outer.Controls.Add(hl, 1, 0);
        outer.Controls.Add(buttons, 0, 1);
        outer.SetColumnSpan(buttons, 2);

        Controls.Add(outer);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    public void ApplyTo(AppSettings s)
    {
        s.FontFamily = _font.SelectedItem as string ?? s.FontFamily;
        s.Colors = SelectedScheme;
        s.Rows = (int)_rows.Value;
        s.ScrollbackLines = (int)_scrollback.Value;
        s.PasteDelayMs = (int)_pasteDelay.Value;
        s.BlinkingCursor = _blink.Checked;
        s.ScrollbackOnErase = _keepErased.Checked;
        s.ResetAttributesAtPrompt = _resetAtPrompt.Checked;
        s.CopyOnSelect = _copyOnSelect.Checked;
        s.RightClickPastes = _rightPaste.Checked;
        _hl.Enabled = _hlEnabled.Checked;
        s.Highlights = _hl.Clone();
    }
}
