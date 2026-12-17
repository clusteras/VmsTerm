using VmsTerm.Core.Config;

namespace VmsTerm;

internal sealed class SettingsDialog : Form
{
    private readonly ComboBox _font = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly ComboBox _colors = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly NumericUpDown _rows = new() { Minimum = 6, Maximum = 72, Width = 70 };
    private readonly NumericUpDown _scrollback = new() { Minimum = 0, Maximum = 100000, Increment = 1000, Width = 90 };
    private readonly NumericUpDown _pasteDelay = new() { Minimum = 0, Maximum = 1000, Width = 70 };
    private readonly CheckBox _blink = new() { Text = "Cursor blinkt", AutoSize = true };
    private readonly CheckBox _copyOnSelect = new() { Text = "Markierten Text sofort kopieren", AutoSize = true };
    private readonly CheckBox _rightPaste = new() { Text = "Rechtsklick fügt ein (Strg+Rechtsklick = Menü)", AutoSize = true };
    private readonly AppSettings _s;
    private readonly Panel _preview = new() { Width = 320, Height = 96, BorderStyle = BorderStyle.FixedSingle };

    private ColorScheme SelectedScheme => Palette.All[Math.Max(0, _colors.SelectedIndex)];

    /// <summary>Vorschau: Beispieltext und die 16 ANSI-Farben des gewählten Schemas.</summary>
    private void PaintPreview(object? sender, PaintEventArgs e)
    {
        var pal = Palette.For(SelectedScheme);
        var g = e.Graphics;
        var area = _preview.ClientRectangle;
        g.Clear(pal.Background);
        using var font = new Font(_font.SelectedItem as string ?? "Consolas", 10f);
        using var bold = new Font(font, FontStyle.Bold);
        int lh = font.Height;
        TextRenderer.DrawText(g, "$ DIRECTORY SYS$LOGIN:", font, new Point(6, 4), pal.Foreground);
        TextRenderer.DrawText(g, "LOGIN.COM;3      4/6", bold, new Point(6, 4 + lh), pal.BoldForeground);
        int sw = Math.Max(8, (area.Width - 12) / 8), sh = Math.Max(6, (area.Height - 12 - 2 * lh) / 2);
        for (int i = 0; i < 16; i++)
        {
            var r = new Rectangle(6 + (i % 8) * sw, 8 + 2 * lh + (i / 8) * sh, sw - 2, sh - 2);
            using var b = new SolidBrush(pal.Ansi[i]);
            g.FillRectangle(b, r);
        }
    }

    private static readonly string[] MonoFonts =
        { "Consolas", "Cascadia Mono", "Cascadia Code", "Lucida Console", "Courier New", "DejaVu Sans Mono", "Source Code Pro" };

    public SettingsDialog(AppSettings s)
    {
        _s = s;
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
        Full(_blink);
        Full(_copyOnSelect);
        Full(_rightPaste);

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange(new Control[] { cancel, ok });
        Full(buttons);

        Controls.Add(grid);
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
        s.CopyOnSelect = _copyOnSelect.Checked;
        s.RightClickPastes = _rightPaste.Checked;
    }
}
