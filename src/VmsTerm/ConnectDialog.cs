using VmsTerm.Core.Config;

namespace VmsTerm;

internal sealed class ConnectDialog : Form
{
    private readonly RadioButton _ssh = new() { Text = "SSH", AutoSize = true, Checked = true };
    private readonly RadioButton _telnet = new() { Text = "Telnet", AutoSize = true };
    private readonly ComboBox _host = new() { Width = 260 };
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Value = 22, Width = 80 };
    private readonly TextBox _user = new() { Width = 260 };
    private readonly TextBox _password = new() { Width = 260, UseSystemPasswordChar = true };
    private readonly ComboBox _termType = new() { Width = 120, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly Label _passwordLabel = new() { Text = "Passwort:", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly List<ConnectionProfile> _recent;
    private bool _portTouched;

    public ConnectionProfile Profile { get; private set; } = new();
    public string Password => _password.Text;

    public ConnectDialog(AppSettings settings, ConnectionProfile? preset = null)
    {
        _recent = settings.RecentConnections;
        Text = "Verbinden";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);
        ShowInTaskbar = false;

        _termType.Items.AddRange(new object[] { "vt420", "vt400", "vt320", "vt220", "vt100" });
        foreach (var r in _recent) _host.Items.Add(r.DisplayName + $"  ({r.Protocol})");

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var proto = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        proto.Controls.AddRange(new Control[] { _ssh, _telnet });

        var portRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        portRow.Controls.Add(_port);

        void Row(string label, Control c)
        {
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left });
            grid.Controls.Add(c);
        }
        Row("Protokoll:", proto);
        Row("Host:", _host);
        Row("Port:", portRow);
        Row("Benutzer:", _user);
        grid.Controls.Add(_passwordLabel);
        grid.Controls.Add(_password);
        Row("Terminaltyp:", _termType);

        var hint = new Label
        {
            Text = "Das Passwort wird nicht gespeichert.",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(3, 8, 3, 3),
        };
        grid.Controls.Add(hint);
        grid.SetColumnSpan(hint, 2);

        var ok = new Button { Text = "Verbinden", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange(new Control[] { cancel, ok });
        grid.Controls.Add(buttons);
        grid.SetColumnSpan(buttons, 2);

        Controls.Add(grid);
        AcceptButton = ok;
        CancelButton = cancel;

        _ssh.CheckedChanged += (_, _) => ProtocolChanged();
        _port.ValueChanged += (_, _) => { if (_port.Focused) _portTouched = true; };
        _host.SelectedIndexChanged += (_, _) =>
        {
            if (_host.SelectedIndex >= 0 && _host.SelectedIndex < _recent.Count)
                { var p = _recent[_host.SelectedIndex]; BeginInvoke(new Action(() => Fill(p))); }
        };

        Fill(preset ?? (_recent.Count > 0 ? _recent[0] : new ConnectionProfile()));
        FormClosing += OnClosing;
    }

    private void Fill(ConnectionProfile p)
    {
        _ssh.Checked = p.Protocol == Protocol.Ssh;
        _telnet.Checked = p.Protocol == Protocol.Telnet;
        _host.Text = p.Host;
        _port.Value = Math.Clamp(p.Port, 1, 65535);
        _user.Text = p.User;
        _termType.Text = string.IsNullOrWhiteSpace(p.TerminalType) ? "vt420" : p.TerminalType;
        _portTouched = p.Port != 22 && p.Port != 23;
        ProtocolChanged();
    }

    private void ProtocolChanged()
    {
        bool ssh = _ssh.Checked;
        _password.Enabled = _passwordLabel.Enabled = ssh;
        _user.PlaceholderText = ssh ? "" : "optional (VMS fragt selbst nach)";
        if (!_portTouched) _port.Value = ssh ? 22 : 23;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!string.IsNullOrEmpty(_host.Text) && _ssh.Checked && !string.IsNullOrEmpty(_user.Text))
            _password.Focus();
        else
            _host.Focus();
    }

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (DialogResult != DialogResult.OK) return;
        var host = _host.Text.Trim();
        int paren = host.IndexOf("  (", StringComparison.Ordinal);
        if (paren > 0) host = host[..paren];
        // Eingabe "user@host" erlauben
        string user = _user.Text.Trim();
        int at = host.IndexOf('@');
        if (at > 0) { user = host[..at]; host = host[(at + 1)..]; }

        if (host.Length == 0)
        {
            MessageBox.Show(this, "Bitte einen Host angeben.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            e.Cancel = true;
            return;
        }
        if (_ssh.Checked && user.Length == 0)
        {
            MessageBox.Show(this, "Für SSH wird ein Benutzername benötigt.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            e.Cancel = true;
            return;
        }
        Profile = new ConnectionProfile
        {
            Host = host,
            Port = (int)_port.Value,
            Protocol = _ssh.Checked ? Protocol.Ssh : Protocol.Telnet,
            User = user,
            TerminalType = string.IsNullOrWhiteSpace(_termType.Text) ? "vt420" : _termType.Text.Trim(),
        };
    }
}
