namespace Threshold.Core.Abstractions;

public interface IBluetoothTransport : IAsyncDisposable
{
    bool IsConnected { get; }

    event Action<ReadOnlyMemory<byte>>? DataReceived;
    event Action? Disconnected;

    Task ConnectAsync(string deviceId, CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);
    Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);
}
