using VmsTerm.Core.Input;

namespace VmsTerm;

/// <summary>Zeigt und ändert die Zuordnung PC-Tasten → VMS-Tasten.</summary>
internal sealed class KeyMapDialog : Form
{
    private readonly KeyMap _map;
    private readonly ListView _list = new()
    {
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = false,
        HideSelection = false,
        Dock = DockStyle.Fill,
    };

    public KeyMap Result => _map;

    public KeyMapDialog(KeyMap current)
    {
        _map = current.Clone();
        Text = "Tastenbelegung";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(640, 620);
        MinimumSize = new Size(480, 400);
        ShowInTaskbar = false;
        MinimizeBox = false;

        _list.Columns.Add("VMS-Taste", 150);
        _list.Columns.Add("PC-Taste(n)", 380);
        _list.DoubleClick += (_, _) => AddKey();
        _list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveKey(); };

        var add = new Button { Text = "Taste zuweisen …", AutoSize = true };
        var remove = new Button { Text = "Zuweisung entfernen", AutoSize = true };
        var reset = new Button { Text = "Standard wiederherstellen", AutoSize = true };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, AutoSize = true };
        add.Click += (_, _) => AddKey();
        remove.Click += (_, _) => RemoveKey();
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Alle Änderungen verwerfen und die Standardbelegung laden?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _map.Clear();
            foreach (var b in KeyMap.CreateDefault().Bindings) _map.Assign(b.Pc, b.Vt);
            Reload();
        };

        var left = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, Dock = DockStyle.Left };
        left.Controls.AddRange(new Control[] { add, remove, reset });
        var right = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Right };
        right.Controls.AddRange(new Control[] { cancel, ok });
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(6) };
        bottom.Controls.Add(left);
        bottom.Controls.Add(right);

        var hint = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 40,
            Padding = new Padding(6),
            Text = "Doppelklick auf eine Zeile, um eine weitere PC-Taste zuzuweisen. " +
                   "Eine VMS-Taste kann mehrere PC-Tasten haben.",
        };

        Controls.Add(_list);
        Controls.Add(hint);
        Controls.Add(bottom);
        AcceptButton = ok;
        CancelButton = cancel;
        Reload();
    }

    private void Reload()
    {
        var selected = (_list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag : null) as VtKey?;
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
            if (selected == vt) item.Selected = true;
        }
        _list.EndUpdate();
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
        // Mehrere Tasten: Auswahl per Menü
        var menu = new ContextMenuStrip();
        foreach (var k in keys)
        {
            var key = k;
            menu.Items.Add(KeyNames.Display(key) + " entfernen", null, (_, _) => { _map.Remove(key); Reload(); });
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Alle entfernen", null, (_, _) => { foreach (var k in keys) _map.Remove(k); Reload(); });
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        var r = _list.SelectedItems[0].Bounds;
        menu.Show(_list, new Point(r.Left + 160, r.Bottom));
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
        ClientSize = new Size(420, 120);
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
