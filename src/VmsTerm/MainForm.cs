using System.Reflection;
using VmsTerm.Core.Config;
using VmsTerm.Core.Net;

namespace VmsTerm;

internal sealed class MainForm : Form
{
    private readonly AppSettings _settings;
    private readonly TerminalControl _term;
    private readonly ToolStripStatusLabel _connLabel = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _modeLabel = new();
    private readonly ToolStripMenuItem _miReconnect, _miDisconnect;
    private IConnection? _conn;
    private ConnectionProfile? _lastProfile;
    private string _lastPassword = "";
    private readonly ConnectionProfile? _startProfile;

    public MainForm(AppSettings settings, ConnectionProfile? startProfile)
    {
        _settings = settings;
        _startProfile = startProfile;
        Text = "VmsTerm";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        KeyPreview = false;

        _term = new TerminalControl(settings) { Dock = DockStyle.Fill };
        _term.StatusChanged += s => _modeLabel.Text = s;

        // Bewusst ToolStrip statt MenuStrip: ein MenuStrip würde beim Loslassen der Alt-Taste
        // aktiviert und Alt+F-Tasten (F13–F20) stören.
        var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, RenderMode = ToolStripRenderMode.System };

        var conn = new ToolStripDropDownButton("Verbindung") { ShowDropDownArrow = false };
        conn.DropDownItems.Add("Verbinden …", null, (_, _) => ShowConnectDialog());
        _miReconnect = new ToolStripMenuItem("Neu verbinden", null, (_, _) => Reconnect());
        _miDisconnect = new ToolStripMenuItem("Trennen", null, (_, _) => Disconnect("getrennt"));
        conn.DropDownItems.Add(_miReconnect);
        conn.DropDownItems.Add(_miDisconnect);
        conn.DropDownItems.Add(new ToolStripSeparator());
        conn.DropDownItems.Add("BREAK senden (Telnet)", null, (_, _) => _conn?.SendBreak());
        conn.DropDownItems.Add(new ToolStripSeparator());
        conn.DropDownItems.Add("Beenden", null, (_, _) => Close());
        conn.DropDownOpening += (_, _) =>
        {
            _miReconnect.Enabled = _lastProfile is not null;
            _miDisconnect.Enabled = _conn?.IsConnected == true;
        };

        var edit = new ToolStripDropDownButton("Bearbeiten") { ShowDropDownArrow = false };
        edit.DropDownItems.Add(new ToolStripMenuItem("Kopieren", null, (_, _) => _term.CopySelection())
            { ShortcutKeyDisplayString = "Strg+Umschalt+C" });
        edit.DropDownItems.Add(new ToolStripMenuItem("Einfügen", null, (_, _) => _term.Paste())
            { ShortcutKeyDisplayString = "Strg+Umschalt+V" });
        edit.DropDownItems.Add("Alles markieren", null, (_, _) => _term.SelectAll());
        edit.DropDownItems.Add(new ToolStripSeparator());
        edit.DropDownItems.Add("Scrollback löschen", null, (_, _) => _term.ClearScrollback());
        edit.DropDownItems.Add("Terminal zurücksetzen", null, (_, _) => _term.ResetTerminal());

        var opts = new ToolStripDropDownButton("Einstellungen") { ShowDropDownArrow = false };
        opts.DropDownItems.Add("Tastenbelegung …", null, (_, _) => ShowKeyMap());
        opts.DropDownItems.Add("Darstellung …", null, (_, _) => ShowSettings());

        var help = new ToolStripDropDownButton("Hilfe") { ShowDropDownArrow = false };
        help.DropDownItems.Add("Tastenübersicht", null, (_, _) => ShowKeyMap());
        help.DropDownItems.Add("Bedienung", null, (_, _) => ShowHelp());
        help.DropDownItems.Add("Über VmsTerm", null, (_, _) => ShowAbout());

        bar.Items.AddRange(new ToolStripItem[] { conn, edit, opts, help });

        var status = new StatusStrip { SizingGrip = true };
        status.Items.AddRange(new ToolStripItem[] { _connLabel, _modeLabel });
        _connLabel.Text = "Nicht verbunden";

        Controls.Add(_term);
        Controls.Add(bar);
        Controls.Add(status);

        if (settings.WindowWidth > 200 && settings.WindowHeight > 150)
            Size = new Size(settings.WindowWidth, settings.WindowHeight);
        else
            Size = new Size(1000, 620);
        if (settings.WindowMaximized) WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(400, 250);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _term.Focus();
        if (_startProfile is not null) ShowConnectDialog(_startProfile);
        else ShowConnectDialog();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _term.Focus();
    }

    // =====================================================================
    // Verbindung
    // =====================================================================

    private void ShowConnectDialog(ConnectionProfile? preset = null)
    {
        _settings.RefreshConnections();
        using var dlg = new ConnectDialog(_settings, preset);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _ = Connect(dlg.Profile, dlg.Password);
    }

    private void Reconnect()
    {
        if (_lastProfile is null) return;
        if (_lastProfile.Protocol == Protocol.Ssh && _lastPassword.Length == 0)
        {
            ShowConnectDialog(_lastProfile);
            return;
        }
        _ = Connect(_lastProfile, _lastPassword);
    }

    private async Task Connect(ConnectionProfile p, string password)
    {
        Disconnect(null);
        _lastProfile = p;
        _lastPassword = password;

        int cols, rows;
        lock (_term.Terminal.SyncRoot) { cols = _term.Terminal.Cols; rows = _term.Terminal.Rows; }

        IConnection c = p.Protocol == Protocol.Ssh
            ? new SshConnection(p.Host, p.Port, p.User, password, p.TerminalType, cols, rows, VerifyHostKey)
            : new TelnetConnection(p.Host, p.Port, p.TerminalType, cols, rows);

        c.DataReceived += _term.FeedFromHost;
        c.Closed += reason =>
        {
            if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(() => OnConnectionClosed(c, reason)));
        };

        _connLabel.Text = $"Verbinde mit {p.Host} …";
        Text = $"{p.DisplayName} – VmsTerm";
        Cursor = Cursors.AppStarting;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await c.ConnectAsync(cts.Token);
        }
        catch (Exception ex)
        {
            c.Dispose();
            Cursor = Cursors.Default;
            _connLabel.Text = "Nicht verbunden";
            Text = "VmsTerm";
            var msg = ex switch
            {
                Renci.SshNet.Common.SshAuthenticationException => "Anmeldung fehlgeschlagen. Benutzername oder Passwort falsch?",
                _ when c is SshConnection { HostKeyRejected: true }
                    => "Der Host-Schlüssel wurde nicht akzeptiert. Verbindung abgebrochen.",
                Renci.SshNet.Common.SshConnectionException when ex.Message.StartsWith("No matching", StringComparison.OrdinalIgnoreCase)
                    => "Server und VmsTerm haben kein gemeinsames SSH-Verfahren gefunden.\n\n" + ex.Message +
                       "\n\nAls Ausweg bleibt Telnet.",
                OperationCanceledException => "Zeitüberschreitung beim Verbindungsaufbau.",
                _ => ex.Message,
            };
            _term.ShowLocalMessage("Verbindung fehlgeschlagen: " + msg);
            MessageBox.Show(this, $"Verbindung zu {p.Host} fehlgeschlagen:\n\n{msg}", "VmsTerm",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Cursor = Cursors.Default;

        _conn = c;
        _term.Connection = c;
        _connLabel.Text = $"Verbunden: {c.Description}";
        UpdateSettings(s => s.AddRecent(p));
        _term.Focus();
    }

    private void OnConnectionClosed(IConnection c, string? reason)
    {
        if (!ReferenceEquals(c, _conn)) return;
        _term.Connection = null;
        _conn = null;
        c.Dispose();
        _connLabel.Text = "Nicht verbunden";
        _term.ShowLocalMessage(reason is null
            ? "Verbindung beendet. Neu verbinden: Menü Verbindung."
            : "Verbindung beendet: " + reason);
    }

    private void Disconnect(string? note)
    {
        var c = _conn;
        if (c is null) return;
        _conn = null;
        _term.Connection = null;
        c.Dispose();
        _connLabel.Text = "Nicht verbunden";
        if (note is not null) _term.ShowLocalMessage("Verbindung " + note + ".");
    }

    /// <summary>Wird vom SSH-Thread aufgerufen.</summary>
    private bool VerifyHostKey(string keyType, string fingerprint)
    {
        var p = _lastProfile!;
        var id = $"{p.Host.ToLowerInvariant()}:{p.Port}";
        return (bool)Invoke(new Func<bool>(() =>
        {
            _settings.RefreshConnections(); // Schlüssel kann in einem anderen Fenster bestätigt worden sein
            if (_settings.KnownHosts.TryGetValue(id, out var known))
            {
                if (known == fingerprint) return true;
                var r = MessageBox.Show(this,
                    $"ACHTUNG: Der Host-Schlüssel von {p.Host} hat sich geändert!\n\n" +
                    $"Bekannt:  {known}\nJetzt:      {fingerprint} ({keyType})\n\n" +
                    "Das kann nach einer Neuinstallation normal sein, aber auch auf einen Angriff hindeuten.\n" +
                    "Trotzdem verbinden und den neuen Schlüssel speichern?",
                    "VmsTerm – Host-Schlüssel geändert", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) return false;
            }
            else
            {
                var r = MessageBox.Show(this,
                    $"Erste Verbindung zu {p.Host}.\n\nHost-Schlüssel ({keyType}):\n{fingerprint}\n\n" +
                    "Diesem Schlüssel vertrauen und ihn speichern?",
                    "VmsTerm – Unbekannter Host", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return false;
            }
            UpdateSettings(s => s.KnownHosts[id] = fingerprint);
            return true;
        }));
    }

    // =====================================================================
    // Dialoge
    // =====================================================================

    private void ShowKeyMap()
    {
        using var dlg = new KeyMapDialog(_settings.LoadCurrent().KeyMap);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        UpdateSettings(s => s.KeyMap = dlg.Result);
    }

    private void ShowSettings()
    {
        using var dlg = new SettingsDialog(_settings.LoadCurrent());
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        UpdateSettings(dlg.ApplyTo);
        _term.ApplySettings();
    }

    private void ShowHelp()
    {
        MessageBox.Show(this,
            "Markieren: mit der linken Maustaste ziehen (Alt+Ziehen = Rechteck),\n" +
            "    Doppelklick = Wort, Dreifachklick = Zeile. Markiertes wird sofort kopiert.\n" +
            "Einfügen: Rechtsklick, mittlere Maustaste, Strg+Umschalt+V oder Umschalt+Einfg.\n" +
            "Kontextmenü: Strg+Rechtsklick.\n" +
            "Zurückblättern: Mausrad, Umschalt+Bild↑/↓, Strg+Umschalt+↑/↓.\n\n" +
            "VMS-Tasten (Standard):\n" +
            "    F6–F12 = F6–F12,  Alt+F3…F10 = F13, F14, Help, Do, F17–F20\n" +
            "    Pos1 = Find, Einfg = Insert Here, Entf = Remove, Ende = Select,\n" +
            "    Bild↑ = Prev Screen, Bild↓ = Next Screen\n" +
            "    Num, /, *, - = PF1–PF4 (auch F1–F4),  Num + = Komma,  Strg+Num + = Minus\n" +
            "    Rücktaste = Delete (DEL)\n\n" +
            "Alles änderbar unter Einstellungen → Tastenbelegung.",
            "VmsTerm – Bedienung", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ShowAbout()
    {
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        MessageBox.Show(this,
            $"VmsTerm {v?.ToString(3)}\nSchlankes VT420-Terminal für OpenVMS\n\n" +
            $"Einstellungen: {AppSettings.DefaultPath}",
            "Über VmsTerm", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // =====================================================================
    // Fenster
    // =====================================================================

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_conn?.IsConnected == true && e.CloseReason == CloseReason.UserClosing)
        {
            var r = MessageBox.Show(this, "Die Verbindung ist noch aktiv. Trennen und beenden?", "VmsTerm",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) { e.Cancel = true; return; }
        }
        UpdateSettings(s =>
        {
            s.WindowMaximized = WindowState == FormWindowState.Maximized;
            if (WindowState == FormWindowState.Normal)
            {
                s.WindowWidth = Width;
                s.WindowHeight = Height;
            }
        });
        Disconnect(null);
        base.OnFormClosing(e);
    }

    private void UpdateSettings(Action<AppSettings> change)
    {
        try { _settings.Update(change); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Einstellungen konnten nicht gespeichert werden:\n" + ex.Message, "VmsTerm",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
