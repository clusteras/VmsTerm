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

        foreach (ColorScheme c in Enum.GetValues<ColorScheme>()) _colors.Items.Add(Palette.DisplayName(c));
        _colors.SelectedIndex = (int)s.Colors;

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
        s.Colors = (ColorScheme)Math.Max(0, _colors.SelectedIndex);
        s.Rows = (int)_rows.Value;
        s.ScrollbackLines = (int)_scrollback.Value;
        s.PasteDelayMs = (int)_pasteDelay.Value;
        s.BlinkingCursor = _blink.Checked;
        s.CopyOnSelect = _copyOnSelect.Checked;
        s.RightClickPastes = _rightPaste.Checked;
    }
}
