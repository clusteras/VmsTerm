using System.Net.Sockets;
using System.Text;

namespace VmsTerm.Core.Net;

/// <summary>Telnet-Client (RFC 854) mit Terminaltyp, Fenstergröße, Binär- und Echo-Optionen.</summary>
public sealed class TelnetConnection : IConnection
{
    private const byte IAC = 255, DONT = 254, DO = 253, WONT = 252, WILL = 251, SB = 250, SE = 240;
    private const byte BRK = 243, NOP = 241;
    private const byte OptBinary = 0, OptEcho = 1, OptSga = 3, OptTtype = 24, OptNaws = 31;
    private const byte TtypeIs = 0, TtypeSend = 1;

    private readonly string _host;
    private readonly int _port;
    private readonly string _terminalType;
    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private readonly object _sendLock = new();
    private int _cols, _rows;
    private bool _nawsEnabled;
    private bool _binaryOut;
    private volatile bool _closed;

    // Zustände des Empfangsautomaten
    private enum RxState { Data, Iac, Option, Sub, SubIac }
    private RxState _rx = RxState.Data;
    private byte _cmd;
    private readonly List<byte> _sub = new();

    public event Action<byte[], int>? DataReceived;
    public event Action<string?>? Closed;

    /// <summary>Abstand der Keepalive-Pakete (IAC NOP), damit Firewalls eine ruhende Verbindung nicht trennen.</summary>
    public TimeSpan KeepAliveInterval { get; init; } = TimeSpan.FromSeconds(30);

    public string Description => $"Telnet {_host}:{_port}";
    public bool IsConnected => _tcp?.Connected == true && !_closed;

    public TelnetConnection(string host, int port, string terminalType, int cols, int rows)
    {
        _host = host;
        _port = port <= 0 ? 23 : port;
        _terminalType = string.IsNullOrWhiteSpace(terminalType) ? "VT420" : terminalType.Trim();
        _cols = cols;
        _rows = rows;
    }

    public async Task ConnectAsync(CancellationToken ct)
    {
        _tcp = new TcpClient { NoDelay = true };
        await _tcp.ConnectAsync(_host, _port, ct).ConfigureAwait(false);
        _stream = _tcp.GetStream();
        // Wir bieten Terminaltyp und Fenstergröße aktiv an.
        SendRaw(new[] { IAC, WILL, OptTtype, IAC, WILL, OptNaws });
        _ = Task.Run(ReceiveLoop);
        _ = Task.Run(KeepAliveLoop);
    }

    private async Task KeepAliveLoop()
    {
        while (true)
        {
            await Task.Delay(KeepAliveInterval).ConfigureAwait(false);
            if (_closed) return;
            SendRaw(new[] { IAC, NOP });
        }
    }

    private async Task ReceiveLoop()
    {
        var buf = new byte[16384];
        var outBuf = new byte[16384];
        string? reason = null;
        try
        {
            while (!_closed)
            {
                int n = await _stream!.ReadAsync(buf).ConfigureAwait(false);
                if (n <= 0) break;
                int m = Process(buf.AsSpan(0, n), outBuf);
                if (m > 0) DataReceived?.Invoke(outBuf, m);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            if (!_closed) reason = ex.Message;
        }
        Shutdown(reason);
    }

    /// <summary>Entfernt Telnet-Befehle aus dem Datenstrom. Öffentlich für Tests.</summary>
    public int Process(ReadOnlySpan<byte> input, byte[] output)
    {
        int o = 0;
        foreach (var b in input)
        {
            switch (_rx)
            {
                case RxState.Data:
                    if (b == IAC) _rx = RxState.Iac;
                    else output[o++] = b;
                    break;
                case RxState.Iac:
                    if (b == IAC) { output[o++] = IAC; _rx = RxState.Data; }
                    else if (b is DO or DONT or WILL or WONT) { _cmd = b; _rx = RxState.Option; }
                    else if (b == SB) { _sub.Clear(); _rx = RxState.Sub; }
                    else _rx = RxState.Data; // NOP, GA usw.
                    break;
                case RxState.Option:
                    HandleOption(_cmd, b);
                    _rx = RxState.Data;
                    break;
                case RxState.Sub:
                    if (b == IAC) _rx = RxState.SubIac;
                    else if (_sub.Count < 1024) _sub.Add(b);
                    break;
                case RxState.SubIac:
                    if (b == SE) { HandleSub(); _rx = RxState.Data; }
                    else { if (b == IAC) _sub.Add(IAC); _rx = RxState.Sub; }
                    break;
            }
        }
        return o;
    }

    private readonly HashSet<byte> _localOn = new();   // Optionen, die wir ausführen (WILL)
    private readonly HashSet<byte> _remoteOn = new();  // Optionen, die der Host ausführt (DO)

    private void HandleOption(byte cmd, byte opt)
    {
        switch (cmd)
        {
            case DO:
                if (opt is OptTtype or OptNaws or OptBinary or OptSga)
                {
                    if (_localOn.Add(opt) && opt is not (OptTtype or OptNaws)) SendRaw(new[] { IAC, WILL, opt });
                    if (opt == OptNaws) { _nawsEnabled = true; SendNaws(); }
                    if (opt == OptBinary) _binaryOut = true;
                }
                else SendRaw(new[] { IAC, WONT, opt });
                break;
            case DONT:
                if (_localOn.Remove(opt)) SendRaw(new[] { IAC, WONT, opt });
                if (opt == OptNaws) _nawsEnabled = false;
                if (opt == OptBinary) _binaryOut = false;
                break;
            case WILL:
                if (opt is OptEcho or OptSga or OptBinary)
                {
                    if (_remoteOn.Add(opt)) SendRaw(new[] { IAC, DO, opt });
                }
                else SendRaw(new[] { IAC, DONT, opt });
                break;
            case WONT:
                if (_remoteOn.Remove(opt)) SendRaw(new[] { IAC, DONT, opt });
                break;
        }
    }

    private void HandleSub()
    {
        if (_sub.Count >= 2 && _sub[0] == OptTtype && _sub[1] == TtypeSend)
        {
            var name = Encoding.ASCII.GetBytes(_terminalType.ToUpperInvariant());
            var msg = new List<byte> { IAC, SB, OptTtype, TtypeIs };
            msg.AddRange(name);
            msg.AddRange(new[] { IAC, SE });
            SendRaw(msg.ToArray());
        }
    }

    private void SendNaws()
    {
        if (!_nawsEnabled) return;
        var msg = new List<byte> { IAC, SB, OptNaws };
        foreach (var v in new[] { _cols >> 8, _cols & 0xFF, _rows >> 8, _rows & 0xFF })
        {
            msg.Add((byte)v);
            if (v == IAC) msg.Add(IAC);
        }
        msg.AddRange(new[] { IAC, SE });
        SendRaw(msg.ToArray());
    }

    public void Resize(int cols, int rows)
    {
        _cols = cols;
        _rows = rows;
        SendNaws();
    }

    public void Send(ReadOnlySpan<byte> data)
    {
        // IAC verdoppeln; CR ohne Binärmodus als CR NUL senden (NVT)
        var buf = new List<byte>(data.Length + 8);
        foreach (var b in data)
        {
            buf.Add(b);
            if (b == IAC) buf.Add(IAC);
            else if (b == 13 && !_binaryOut) buf.Add(0);
        }
        SendRaw(buf.ToArray());
    }

    public void SendBreak() => SendRaw(new[] { IAC, BRK });

    private void SendRaw(byte[] data)
    {
        if (_stream is null) { RawSink?.Invoke(data); return; }
        if (_closed) return;
        try
        {
            lock (_sendLock) _stream.Write(data, 0, data.Length);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            Shutdown(ex.Message);
        }
    }

    /// <summary>Nur für Tests: nimmt gesendete Bytes auf, solange keine Verbindung besteht.</summary>
    public Action<byte[]>? RawSink { get; set; }

    private void Shutdown(string? reason)
    {
        if (_closed) return;
        _closed = true;
        try { _tcp?.Close(); } catch { /* ignorieren */ }
        Closed?.Invoke(reason);
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        try { _tcp?.Close(); } catch { /* ignorieren */ }
    }
}
