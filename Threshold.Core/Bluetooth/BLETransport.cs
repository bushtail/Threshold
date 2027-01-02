using Threshold.Core.Abstractions;
namespace Threshold.Core.Bluetooth;

public sealed class BLETransport : IAsyncDisposable
{
    private static readonly TimeSpan SysExTimeout = TimeSpan.FromMilliseconds(100);

    private readonly IBLEGATTClient _GATTClient;
    private readonly BLESysExAssembler _assembler = new(SysExTimeout);
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly Timer _flushTimer;
    private readonly object _gate = new();
    private readonly Queue<BLEDataMessage> _pendingMessages = new();

    private readonly Guid _serviceUUID;
    private readonly Guid _notifyUUID;
    private readonly Guid _writeWithResponseUUID;
    private readonly Guid _writeWithoutResponseUUID;

    private bool _disposed;
    private bool _dispatching;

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
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            _flushTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        return _GATTClient.DisconnectAsync(cancellationToken);
    }

    private void OnNotificationReceived(Guid characteristicUUID, byte[] data)
    {
        lock (_gate)
        {
            if (_disposed || characteristicUUID != _notifyUUID)
            {
                return;
            }

            foreach (var message in _assembler.Append(data, characteristicUUID, DateTimeOffset.UtcNow))
            {
                _pendingMessages.Enqueue(message);
            }

            _flushTimer.Change(SysExTimeout, Timeout.InfiniteTimeSpan);
        }

        DispatchPendingMessages();
    }

    private void FlushExpired(object? state)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var message = _assembler.FlushExpired(DateTimeOffset.UtcNow);

            if (message is not null)
            {
                _pendingMessages.Enqueue(message.Value);
            }
        }

        DispatchPendingMessages();
    }

    // Messages are delivered by one drainer at a time, in queue order, and no lock is held while subscribers run,
    // so a subscriber may re-enter this transport (for example by disposing it) without deadlocking.
    private void DispatchPendingMessages()
    {
        lock (_gate)
        {
            if (_dispatching)
            {
                return;
            }

            _dispatching = true;
        }

        while (true)
        {
            BLEDataMessage message;

            lock (_gate)
            {
                if (_disposed || _pendingMessages.Count == 0)
                {
                    _pendingMessages.Clear();
                    _dispatching = false;

                    return;
                }

                message = _pendingMessages.Dequeue();
            }

            try
            {
                DataReceived?.Invoke(message);
            }
            catch (Exception)
            {
                // A subscriber fault must not escape the GATT or timer callback or stop later messages.
            }
        }
    }

    private void OnDisconnected()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _flushTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        Disconnected?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            _pendingMessages.Clear();
            _flushTimer.Dispose();
            _assembler.Dispose();
        }

        _GATTClient.NotificationReceived -= OnNotificationReceived;
        _GATTClient.Disconnected -= OnDisconnected;

        _writeGate.Dispose();

        await _GATTClient.DisposeAsync();
    }
}
