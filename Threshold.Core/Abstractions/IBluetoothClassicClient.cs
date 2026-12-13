namespace Threshold.Core.Abstractions;

public interface IBluetoothClassicClient : IAsyncDisposable
{
    bool IsConnected { get; }

    Task<Stream> ConnectAsync(string deviceIdentifier, Guid serviceUUID, CancellationToken cancellationToken = default);

    Task DisconnectAsync(CancellationToken cancellationToken = default);
}
