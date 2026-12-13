namespace Threshold.Core.Abstractions;

public interface IBLEGATTClient : IAsyncDisposable
{
    bool IsConnected { get; }

    event Action<Guid, byte[]>? NotificationReceived;

    event Action? Disconnected;

    Task ConnectAsync(string deviceIdentifier, CancellationToken cancellationToken = default);

    Task DisconnectAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> DiscoverServiceUUIDsAsync(CancellationToken cancellationToken = default);

    Task EnableNotificationsAsync(Guid serviceUUID, Guid characteristicUUID, CancellationToken cancellationToken = default);

    Task WriteAsync(Guid serviceUUID, Guid characteristicUUID, ReadOnlyMemory<byte> data, bool withResponse, CancellationToken cancellationToken = default);

    Task<int> RequestMTUAsync(int requestedMTU, CancellationToken cancellationToken = default);
}
