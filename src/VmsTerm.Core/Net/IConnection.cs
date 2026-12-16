namespace VmsTerm.Core.Net;

public interface IConnection : IDisposable
{
    /// <summary>Daten vom Host. Wird auf einem Hintergrund-Thread ausgelöst.</summary>
    event Action<byte[], int>? DataReceived;

    /// <summary>Verbindung beendet. Argument: Grund (oder null bei normalem Ende).</summary>
    event Action<string?>? Closed;

    string Description { get; }
    bool IsConnected { get; }

    Task ConnectAsync(CancellationToken ct);
    void Send(ReadOnlySpan<byte> data);
    void Resize(int cols, int rows);
    void SendBreak();
}
