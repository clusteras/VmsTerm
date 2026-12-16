using VmsTerm.Core.Input;

namespace VmsTerm;

/// <summary>Zeigt und ändert die Zuordnung PC-Tasten → VMS-Tasten.</summary>
internal sealed class KeyMapDialog : Form
{
    private readonly KeyMap _map;
    private readonly string _original;
    private readonly ListView _list = new()
    {
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = false,
        HideSelection = false,
        Dock = DockStyle.Fill,
    };
    private readonly Button _add = new() { Text = "PC-Taste hinzufügen …", AutoSize = true };
    private readonly Button _remove = new() { Text = "Zuweisung entfernen …", AutoSize = true };
    private readonly Button _resetKey = new() { Text = "Standard für diese Taste", AutoSize = true };

    public KeyMap Result => _map;

    /// <summary>Wahr, wenn sich die Belegung gegenüber dem Öffnen des Dialogs geändert hat.</summary>
    public bool Changed => Fingerprint(_map) != _original;

    public KeyMapDialog(KeyMap current)
    {
        _map = current.Clone();
        _original = Fingerprint(_map);
        Text = "Tastenbelegung";
        StartPosition = FormStartPosition.CenterParent;
        // Größen in Punkt der Dialogschrift; bei 125 % oder 150 % Windows-Skalierung wächst alles mit.
        AutoScaleMode = AutoScaleMode.Font;
        AutoScaleDimensions = new SizeF(7F, 15F);
        ClientSize = new Size(720, 600);
        MinimumSize = new Size(560, 420);
        ShowInTaskbar = false;
        MinimizeBox = false;

        _list.Columns.Add("VMS-Taste", 170);
        _list.Columns.Add("PC-Taste(n)", 480);
        _list.DoubleClick += (_, _) => AddKey();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) { RemoveKey(); e.Handled = true; }
            else if (e.KeyCode == Keys.Insert) { AddKey(); e.Handled = true; }
        };
        _list.SelectedIndexChanged += (_, _) => UpdateButtons();
        _list.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            var hit = _list.HitTest(e.Location).Item;
            if (hit is null) return;
            hit.Selected = true;
            ShowRowMenu(e.Location);
        };

        var resetAll = new Button { Text = "Alles auf Standard", AutoSize = true };
        var ok = new Button { Text = "Speichern", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, AutoSize = true };
        _add.Click += (_, _) => AddKey();
        _remove.Click += (_, _) => RemoveKey();
        _resetKey.Click += (_, _) => ResetSelectedKey();
        resetAll.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Alle Änderungen verwerfen und die Standardbelegung laden?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _map.Clear();
            foreach (var b in KeyMap.CreateDefault().Bindings) _map.Assign(b.Pc, b.Vt);
            Reload();
        };

        // Knopfleiste: wächst mit Schrift und Skalierung und bricht bei Bedarf um, statt Knöpfe abzuschneiden.
        var left = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, WrapContents = true };
        left.Controls.AddRange(new Control[] { _add, _remove, _resetKey, resetAll });
        var right = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
        };
        right.Controls.AddRange(new Control[] { cancel, ok });
        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, RowCount = 1, Padding = new Padding(4),
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(left, 0, 0);
        bottom.Controls.Add(right, 1, 0);

        var hint = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            MaximumSize = new Size(10000, 0),
            Padding = new Padding(6),
            Text = "Doppelklick oder Einfg: weitere PC-Taste zuweisen.  Entf oder Rechtsklick: Zuweisung entfernen.\n" +
                   "Eine VMS-Taste kann mehrere PC-Tasten haben. Gespeichert wird mit „Speichern“.",
        };

        Controls.Add(_list);
        Controls.Add(hint);
        Controls.Add(bottom);
        AcceptButton = ok;
        CancelButton = cancel;
        Reload();
    }

    /// <summary>Schließen über das X oder Esc mit ungespeicherten Änderungen: nachfragen.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || DialogResult == DialogResult.OK || !Changed) return;
        var r = MessageBox.Show(this, "Die Tastenbelegung wurde geändert. Änderungen speichern?", Text,
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (r == DialogResult.Yes) DialogResult = DialogResult.OK;
        else if (r == DialogResult.Cancel) e.Cancel = true;
    }

    private static string Fingerprint(KeyMap m) =>
        string.Join("|", m.Bindings.Select(b => b.Pc.ToUpperInvariant() + "=" + b.Vt).OrderBy(x => x, StringComparer.Ordinal));

    private void UpdateButtons()
    {
        var vt = SelectedKey;
        _add.Enabled = vt is not null;
        _remove.Enabled = vt is { } v && _map.KeysFor(v).Any();
        _resetKey.Enabled = vt is not null;
    }

    private void ShowRowMenu(Point at)
    {
        if (SelectedKey is not { } vt) return;
        var menu = new ContextMenuStrip();
        menu.Items.Add("PC-Taste hinzufügen …", null, (_, _) => AddKey());
        var keys = _map.KeysFor(vt).ToList();
        foreach (var k in keys)
        {
            var key = k;
            menu.Items.Add($"„{KeyNames.Display(key)}“ entfernen", null, (_, _) => { _map.Remove(key); Reload(); });
        }
        if (keys.Count > 1)
            menu.Items.Add("Alle Zuweisungen entfernen", null, (_, _) => { foreach (var k in keys) _map.Remove(k); Reload(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Standard für diese Taste", null, (_, _) => ResetSelectedKey());
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(_list, at);
    }

    /// <summary>Setzt die gewählte VMS-Taste auf ihre Standard-PC-Tasten zurück.</summary>
    private void ResetSelectedKey()
    {
        if (SelectedKey is not { } vt) return;
        foreach (var k in _map.KeysFor(vt).ToList()) _map.Remove(k);
        foreach (var b in KeyMap.CreateDefault().Bindings.Where(b => b.Vt == vt))
        {
            // Eine Standardtaste, die inzwischen anders belegt ist, wird nicht stillschweigend umgelegt.
            if (_map.TryGet(b.Pc, out var other) && other != vt) continue;
            _map.Assign(b.Pc, b.Vt);
        }
        Reload();
    }

    private void Reload()
    {
        var selected = SelectedKey;
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Groups.Clear();
        var groups = new Dictionary<string, ListViewGroup>();
        foreach (VtKey vt in Enum.GetValues<VtKey>())
        {
            var gname = VtKeyInfo.Group(vt);
            if (!groups.TryGetValue(gname, out var grp))
            {
                grp = new ListViewGroup(gname);
                groups[gname] = grp;
                _list.Groups.Add(grp);
            }
            var keys = _map.KeysFor(vt).Select(KeyNames.Display).ToList();
            var item = new ListViewItem(new[]
            {
                VtKeyInfo.DisplayName(vt),
                keys.Count == 0 ? "— nicht belegt —" : string.Join(",   ", keys),
            }, grp) { Tag = vt };
            if (keys.Count == 0) item.ForeColor = SystemColors.GrayText;
            _list.Items.Add(item);
            if (selected == vt) { item.Selected = true; item.Focused = true; }
        }
        _list.EndUpdate();
        _list.SelectedItems.Cast<ListViewItem>().FirstOrDefault()?.EnsureVisible();
        UpdateButtons();
    }

    private VtKey? SelectedKey => _list.SelectedItems.Count > 0 ? (VtKey)_list.SelectedItems[0].Tag! : null;

    private void AddKey()
    {
        if (SelectedKey is not { } vt) return;
        using var cap = new KeyCaptureDialog(VtKeyInfo.DisplayName(vt));
        if (cap.ShowDialog(this) != DialogResult.OK || cap.Captured is null) return;
        var pc = cap.Captured;

        if (_map.TryGet(pc, out var existing) && existing != vt)
        {
            var answer = MessageBox.Show(this,
                $"„{KeyNames.Display(pc)}“ ist bereits mit {VtKeyInfo.DisplayName(existing)} belegt.\n\nAuf {VtKeyInfo.DisplayName(vt)} umlegen?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
        }
        if (pc == "Alt+F4" || pc.EndsWith("+Alt+F4"))
        {
            MessageBox.Show(this,
                "Hinweis: Alt+F4 schließt in anderen Programmen das Fenster. In VmsTerm wird die Kombination an VMS gesendet, " +
                "das Fenster schließt du dann über das X oben rechts.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        _map.Assign(pc, vt);
        Reload();
    }

    private void RemoveKey()
    {
        if (SelectedKey is not { } vt) return;
        var keys = _map.KeysFor(vt).ToList();
        if (keys.Count == 0) return;
        if (keys.Count == 1)
        {
            _map.Remove(keys[0]);
            Reload();
            return;
        }
        // Mehrere PC-Tasten: Auswahl per Menü unter der Zeile
        var r = _list.SelectedItems[0].Bounds;
        ShowRowMenu(new Point(r.Left + _list.Columns[0].Width, r.Bottom));
    }
}

/// <summary>Wartet auf eine Tastenkombination und liefert sie in der Textform der Belegung.</summary>
internal sealed class KeyCaptureDialog : Form
{
    private readonly Label _label;
    public string? Captured { get; private set; }

    public KeyCaptureDialog(string vtName)
    {
        Text = "Taste zuweisen";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Font;
        AutoScaleDimensions = new SizeF(7F, 15F);
        ClientSize = new Size(420, 140);
        KeyPreview = true;

        _label = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Text = $"Drücke jetzt die PC-Taste bzw. Tastenkombination für\n\n{vtName}\n\n(Esc allein = Abbrechen)",
        };
        Controls.Add(_label);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (msg.Msg is KeyNames.WM_KEYDOWN or KeyNames.WM_SYSKEYDOWN)
        {
            var name = KeyNames.FromMessage(ref msg, keyData);
            if (name is null) return true; // nur Modifikator: weiter warten
            if (name == "Escape")
            {
                DialogResult = DialogResult.Cancel;
                return true;
            }
            Captured = name;
            DialogResult = DialogResult.OK;
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == KeyNames.WM_SYSCHAR) return;
        base.WndProc(ref m);
    }
}
