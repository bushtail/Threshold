using Threshold.Core.Abstractions;
namespace Threshold.Core.Bluetooth;

public sealed class BLETransport : IAsyncDisposable
{
    private static readonly TimeSpan SysExTimeout = TimeSpan.FromMilliseconds(100);

    private readonly IBLEGATTClient _GATTClient;
    private readonly BLESysExAssembler _assembler = new(SysExTimeout);
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly Timer _flushTimer;

    private readonly Guid _serviceUUID;
    private readonly Guid _notifyUUID;
    private readonly Guid _writeWithResponseUUID;
    private readonly Guid _writeWithoutResponseUUID;

    private bool _disposed;

    public bool IsConnected => _GATTClient.IsConnected;

    public event Action<BLEDataMessage>? DataReceived;

    public event Action? Disconnected;

    public BLETransport(IBLEGATTClient GATTClient, Guid serviceUUID, Guid notifyUUID, Guid writeWithResponseUUID, Guid writeWithoutResponseUUID)
    {
        _GATTClient = GATTClient;
        _serviceUUID = serviceUUID;
        _notifyUUID = notifyUUID;
        _writeWithResponseUUID = writeWithResponseUUID;
        _writeWithoutResponseUUID = writeWithoutResponseUUID;
        _flushTimer = new Timer(FlushExpired);

        _GATTClient.NotificationReceived += OnNotificationReceived;
        _GATTClient.Disconnected += OnDisconnected;
    }

    public async Task ConnectAsync(string deviceIdentifier, int? requestedMTU = null, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _GATTClient.ConnectAsync(deviceIdentifier, cancellationToken);

        var serviceUUIDs = await _GATTClient.DiscoverServiceUUIDsAsync(cancellationToken);

        if (!serviceUUIDs.Contains(_serviceUUID))
        {
            await _GATTClient.DisconnectAsync(cancellationToken);

            throw new InvalidOperationException($"The device does not expose service {_serviceUUID}.");
        }

        if (requestedMTU is > 0)
        {
            await _GATTClient.RequestMTUAsync(requestedMTU.Value, cancellationToken);
        }

        await _GATTClient.EnableNotificationsAsync(_serviceUUID, _notifyUUID, cancellationToken);
    }

    public async Task WriteAsync(ReadOnlyMemory<byte> data, bool withResponse, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_GATTClient.IsConnected)
        {
            throw new InvalidOperationException("The BLE device is disconnected.");
        }

        var characteristicUUID = withResponse ? _writeWithResponseUUID : _writeWithoutResponseUUID;

        await _writeGate.WaitAsync(cancellationToken);

        try
        {
            await _GATTClient.WriteAsync(_serviceUUID, characteristicUUID, data, withResponse, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _flushTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        return _GATTClient.DisconnectAsync(cancellationToken);
    }

    private void OnNotificationReceived(Guid characteristicUUID, byte[] data)
    {
        if (_disposed || characteristicUUID != _notifyUUID)
        {
            return;
        }

        var messages = _assembler.Append(data, characteristicUUID, DateTimeOffset.UtcNow);

        foreach (var message in messages)
        {
            DataReceived?.Invoke(message);
        }

        _flushTimer.Change(SysExTimeout, Timeout.InfiniteTimeSpan);
    }

    private void FlushExpired(object? state)
    {
        if (_disposed)
        {
            return;
        }

        var message = _assembler.FlushExpired(DateTimeOffset.UtcNow);

        if (message is not null)
        {
            DataReceived?.Invoke(message.Value);
        }
    }

    private void OnDisconnected()
    {
        _flushTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        Disconnected?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _GATTClient.NotificationReceived -= OnNotificationReceived;
        _GATTClient.Disconnected -= OnDisconnected;

        _flushTimer.Dispose();
        _assembler.Dispose();
        _writeGate.Dispose();

        await _GATTClient.DisposeAsync();
    }
}
