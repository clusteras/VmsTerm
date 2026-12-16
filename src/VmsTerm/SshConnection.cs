using System.Reflection;
using System.Security.Cryptography;
using Renci.SshNet;
using Renci.SshNet.Common;
using VmsTerm.Core.Net;

namespace VmsTerm;

/// <summary>SSH-Verbindung über SSH.NET mit Passwort- und Keyboard-Interactive-Anmeldung.</summary>
internal sealed class SshConnection : IConnection
{
    private readonly string _host;
    private readonly int _port;
    private readonly string _user;
    private readonly string _password;
    private readonly string _terminalType;
    private readonly int _cols, _rows;
    private readonly Func<string, string, bool> _verifyHostKey;

    private SshClient? _client;
    private ShellStream? _shell;
    private readonly object _sendLock = new();
    private volatile bool _closed;

    public event Action<byte[], int>? DataReceived;
    public event Action<string?>? Closed;

    public string Description => $"SSH {_user}@{_host}:{_port}";
    public bool IsConnected => !_closed && _client?.IsConnected == true;

    /// <summary>Der Benutzer hat dem Host-Schlüssel nicht vertraut; daran ist der Aufbau gescheitert.</summary>
    public bool HostKeyRejected { get; private set; }

    /// <param name="verifyHostKey">(Schlüsseltyp, SHA256-Fingerprint) → vertrauen?</param>
    public SshConnection(string host, int port, string user, string password, string terminalType,
        int cols, int rows, Func<string, string, bool> verifyHostKey)
    {
        _host = host;
        _port = port <= 0 ? 22 : port;
        _user = user;
        _password = password;
        _terminalType = string.IsNullOrWhiteSpace(terminalType) ? "vt420" : terminalType.Trim();
        _cols = cols;
        _rows = rows;
        _verifyHostKey = verifyHostKey;
    }

    public Task ConnectAsync(CancellationToken ct) => Task.Run(() =>
    {
        var kbd = new KeyboardInteractiveAuthenticationMethod(_user);
        kbd.AuthenticationPrompt += (_, e) =>
        {
            foreach (var p in e.Prompts) p.Response = _password;
        };
        var pwd = new PasswordAuthenticationMethod(_user, _password);
        var info = new ConnectionInfo(_host, _port, _user, pwd, kbd)
        {
            Timeout = TimeSpan.FromSeconds(20),
        };
        // OpenVMS V7.3-2 hat nur einen DSA-Host-Schlüssel (ssh-dss). Schlüsselaustausch
        // diffie-hellman-group1-sha1, aes128-cbc und hmac-sha1 bringt SSH.NET selbst noch mit.
        SshDss.Register(info);

        _client = new SshClient(info)
        {
            // Hält Firewalls und NAT-Router wach und erkennt tote Verbindungen (wie im OpenVMS-Plugin: 30 s).
            KeepAliveInterval = TimeSpan.FromSeconds(30),
        };
        _client.HostKeyReceived += (_, e) =>
        {
            var fp = "SHA256:" + Convert.ToBase64String(SHA256.HashData(e.HostKey)).TrimEnd('=');
            e.CanTrust = _verifyHostKey(e.HostKeyName, fp);
            HostKeyRejected = !e.CanTrust;
        };
        _client.ErrorOccurred += (_, e) => Shutdown(e.Exception.Message);

        ct.ThrowIfCancellationRequested();
        _client.Connect();
        _shell = _client.CreateShellStream(_terminalType, (uint)_cols, (uint)_rows, 0, 0, 65536);
        _shell.Closed += (_, _) => Shutdown(null);

        var reader = new Thread(ReadLoop) { IsBackground = true, Name = "SSH-Empfang" };
        reader.Start();
    }, ct);

    private void ReadLoop()
    {
        var buf = new byte[16384];
        string? reason = null;
        try
        {
            while (!_closed)
            {
                int n = _shell!.Read(buf, 0, buf.Length);
                if (n > 0)
                {
                    DataReceived?.Invoke(buf, n);
                    continue;
                }
                // 0 Bytes: entweder Ende der Verbindung oder (ältere SSH.NET-Versionen) noch keine Daten
                if (_client?.IsConnected != true) break;
                Thread.Sleep(10);
            }
        }
        catch (Exception ex) when (ex is ObjectDisposedException or SshException or IOException)
        {
            if (!_closed) reason = ex.Message;
        }
        Shutdown(reason);
    }

    public void Send(ReadOnlySpan<byte> data)
    {
        if (_closed || _shell is null) return;
        var copy = data.ToArray();
        try
        {
            lock (_sendLock)
            {
                _shell.Write(copy, 0, copy.Length);
                _shell.Flush();
            }
        }
        catch (Exception ex) when (ex is ObjectDisposedException or SshException or IOException)
        {
            Shutdown(ex.Message);
        }
    }

    public void Resize(int cols, int rows)
    {
        if (_shell is null || _closed) return;
        try
        {
            // Neuere SSH.NET-Versionen: ShellStream.ChangeWindowSize
            var m = _shell.GetType().GetMethod("ChangeWindowSize", BindingFlags.Public | BindingFlags.Instance);
            if (m is not null)
            {
                m.Invoke(_shell, Args(m, cols, rows));
                return;
            }
            // Sonst direkt über den internen Kanal
            var f = typeof(ShellStream).GetField("_channel", BindingFlags.NonPublic | BindingFlags.Instance);
            var channel = f?.GetValue(_shell);
            var req = channel?.GetType().GetMethod("SendWindowChangeRequest",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (req is not null) req.Invoke(channel, Args(req, cols, rows));
        }
        catch (Exception)
        {
            // Nicht kritisch: VMS stellt die Breite selbst per SET TERMINAL ein.
        }
    }

    private static object[] Args(MethodInfo m, int cols, int rows)
    {
        var ps = m.GetParameters();
        var values = new object[] { cols, rows, 0, 0 };
        var result = new object[ps.Length];
        for (int i = 0; i < ps.Length; i++)
            result[i] = Convert.ChangeType(i < values.Length ? values[i] : 0, ps[i].ParameterType);
        return result;
    }

    public void SendBreak()
    {
        // SSH kennt kein Telnet-BREAK; bewusst ohne Funktion.
    }

    private void Shutdown(string? reason)
    {
        if (_closed) return;
        _closed = true;
        // Abbau nicht im SSH.NET-Ereignis-Thread, sonst droht ein Deadlock
        var shell = _shell;
        var client = _client;
        Task.Run(() =>
        {
            try { shell?.Dispose(); } catch { /* ignorieren */ }
            try { client?.Disconnect(); } catch { /* ignorieren */ }
        });
        Closed?.Invoke(reason);
    }

    public void Dispose()
    {
        _closed = true;
        try { _shell?.Dispose(); } catch { /* ignorieren */ }
        try { _client?.Dispose(); } catch { /* ignorieren */ }
    }
}
