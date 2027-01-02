using Threshold.Core.Models.Bluetooth;
namespace Threshold.Core.Bluetooth;

public sealed class BTManager : IAsyncDisposable
{
    private static readonly Guid SerialPortServiceUUID = Guid.Parse("00001101-0000-1000-8000-00805F9B34FB");

    private readonly BTScanner _scanner = new();
    private readonly BTCommandQueue _commands = new();
    private readonly SemaphoreSlim _commandSignal = new(0);
    private readonly SemaphoreSlim _connectionGate = new(1, 1);
    private readonly object _linkGate = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Task _commandWorker;

    private BLETransport? _BLETransport;
    private BTClassic? _classic;
    private Stream? _classicStream;
    private CancellationTokenSource? _classicReadCancellation;
    private Task? _classicReadTask;
    private int _disconnectNotified;
    private bool _disposed;

    public bool IsConnected => _BLETransport?.IsConnected == true || _classic?.IsConnected == true;

    public event Action<BTReceivedData>? DataReceived;

    public event Action? Disconnected;

    public event Action<BTCommand, Exception>? WriteFailed;

    public BTManager()
    {
        _commandWorker = ProcessCommandsAsync(_shutdown.Token);
    }

    public Task<IReadOnlyList<DiscoveredBluetoothDevice>> ScanBLEAsync(CancellationToken cancellationToken = default)
    {
        return _scanner.ScanBLEAsync(cancellationToken);
    }

    public Task<IReadOnlyList<DiscoveredBluetoothDevice>> ScanClassicAsync(CancellationToken cancellationToken = default)
    {
        return _scanner.ScanClassicAsync(cancellationToken);
    }

    public async Task ConnectBLEAsync(string deviceIdentifier, Guid serviceUUID, Guid notifyUUID, Guid writeWithResponseUUID, Guid writeWithoutResponseUUID, int? requestedMTU = null, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _connectionGate.WaitAsync(cancellationToken);

        try
        {
            await DisconnectCoreAsync();

            var transport = new BLETransport(new BLEGATTClient(), serviceUUID, notifyUUID, writeWithResponseUUID, writeWithoutResponseUUID);

            transport.DataReceived += OnBLEDataReceived;
            transport.Disconnected += OnDisconnected;

            try
            {
                await transport.ConnectAsync(deviceIdentifier, requestedMTU, cancellationToken);

                lock (_linkGate)
                {
                    _BLETransport = transport;
                }

                _disconnectNotified = 0;
            }
            catch
            {
                transport.DataReceived -= OnBLEDataReceived;
                transport.Disconnected -= OnDisconnected;

                await transport.DisposeAsync();

                throw;
            }
        }
        finally
        {
            _connectionGate.Release();
        }
    }

    public async Task ConnectClassicAsync(string deviceIdentifier, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _connectionGate.WaitAsync(cancellationToken);

        try
        {
            await DisconnectCoreAsync();

            var classic = new BTClassic();

            try
            {
                var stream = await classic.ConnectAsync(deviceIdentifier, SerialPortServiceUUID, cancellationToken);
                var readCancellation = new CancellationTokenSource();

                lock (_linkGate)
                {
                    _classic = classic;
                    _classicStream = stream;
                    _classicReadCancellation = readCancellation;
                }

                _disconnectNotified = 0;

                var readTask = ReadClassicAsync(stream, readCancellation.Token);

                lock (_linkGate)
                {
                    _classicReadTask = readTask;
                }
            }
            catch
            {
                await classic.DisposeAsync();

                throw;
            }
        }
        finally
        {
            _connectionGate.Release();
        }
    }

    public void SendWriteCommand(BTCommand command, bool priority = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!IsConnected)
        {
            throw new InvalidOperationException("No Bluetooth device is connected.");
        }

        _commands.Enqueue(command, priority);
        _commandSignal.Release();
    }

    public bool IsCommandInQueue(string commandID)
    {
        return _commands.Contains(commandID);
    }

    public bool RemoveCommandFromQueue(string commandID)
    {
        return _commands.Remove(commandID);
    }

    public async Task DisconnectAsync()
    {
        await _connectionGate.WaitAsync();

        try
        {
            await DisconnectCoreAsync();
        }
        finally
        {
            _connectionGate.Release();
        }
    }

    // Callers must hold _connectionGate. Not reentrant, so ConnectBLEAsync and ConnectClassicAsync call this directly.
    private async Task DisconnectCoreAsync()
    {
        _commands.Clear();

        BLETransport? transport;
        BTClassic? classic;
        CancellationTokenSource? readCancellation;
        Task? readTask;

        lock (_linkGate)
        {
            transport = _BLETransport;
            classic = _classic;
            readCancellation = _classicReadCancellation;
            readTask = _classicReadTask;

            _BLETransport = null;
            _classic = null;
            _classicStream = null;
            _classicReadCancellation = null;
            _classicReadTask = null;
        }

        readCancellation?.Cancel();

        try
        {
            if (transport is not null)
            {
                transport.DataReceived -= OnBLEDataReceived;
                transport.Disconnected -= OnDisconnected;

                await transport.DisposeAsync();
            }

            if (classic is not null)
            {
                await classic.DisposeAsync();
            }

            if (readTask is not null)
            {
                try
                {
                    await readTask;
                }
                catch (Exception)
                {
                    // The read loop already reported its fault through Disconnected; teardown must still finish.
                }
            }
        }
        finally
        {
            readCancellation?.Dispose();

            NotifyDisconnected();
        }
    }

    private async Task ProcessCommandsAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await _commandSignal.WaitAsync(cancellationToken);

                while (_commands.TryDequeue(out var command))
                {
                    if (command is null)
                    {
                        continue;
                    }

                    try
                    {
                        BLETransport? transport;
                        Stream? stream;

                        lock (_linkGate)
                        {
                            transport = _BLETransport;
                            stream = _classicStream;
                        }

                        if (transport is not null)
                        {
                            await transport.WriteAsync(command.Data, command.WithResponse, cancellationToken);

                            continue;
                        }

                        if (stream is not null)
                        {
                            await stream.WriteAsync(command.Data, cancellationToken);
                            await stream.FlushAsync(cancellationToken);

                            continue;
                        }

                        throw new InvalidOperationException("No Bluetooth device is connected.");
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        try
                        {
                            WriteFailed?.Invoke(command, exception);
                        }
                        catch (Exception)
                        {
                            // A WriteFailed subscriber fault must not stop the remaining queued commands.
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task ReadClassicAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[1024];

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var count = await stream.ReadAsync(buffer, cancellationToken);

                if (count == 0)
                {
                    break;
                }

                var data = buffer.AsSpan(0, count).ToArray();

                try
                {
                    DataReceived?.Invoke(new BTReceivedData(data, null, EBluetoothConnectionType.Classic));
                }
                catch (Exception)
                {
                    // A subscriber fault must not end the read loop while the socket is still healthy.
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (IOException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        finally
        {
            try
            {
                // Release the socket when the link was lost. If DisconnectCoreAsync already took it, it owns the teardown.
                var classic = TakeClassicLinkIfCurrent(stream);

                if (classic is not null)
                {
                    await classic.DisposeAsync();
                }
            }
            finally
            {
                NotifyDisconnected();
            }
        }
    }

    private BTClassic? TakeClassicLinkIfCurrent(Stream stream)
    {
        lock (_linkGate)
        {
            if (!ReferenceEquals(_classicStream, stream))
            {
                return null;
            }

            var classic = _classic;

            _classic = null;
            _classicStream = null;
            _classicReadCancellation?.Dispose();
            _classicReadCancellation = null;
            _classicReadTask = null;

            return classic;
        }
    }

    private void OnBLEDataReceived(BLEDataMessage message)
    {
        DataReceived?.Invoke(new BTReceivedData(message.Data, message.CharacteristicUUID, EBluetoothConnectionType.BLE));
    }

    private void OnDisconnected()
    {
        _commands.Clear();

        BLETransport? transport;

        lock (_linkGate)
        {
            transport = _BLETransport;
            _BLETransport = null;
        }

        if (transport is not null)
        {
            transport.DataReceived -= OnBLEDataReceived;
            transport.Disconnected -= OnDisconnected;

            // This handler is synchronous and runs on a native callback thread, so the async dispose is started without waiting.
            _ = DisposeTransportAsync(transport);
        }

        NotifyDisconnected();
    }

    private static async Task DisposeTransportAsync(BLETransport transport)
    {
        try
        {
            await transport.DisposeAsync();
        }
        catch (Exception)
        {
            // The link is already lost, so there is nothing further to release here.
        }
    }

    private void NotifyDisconnected()
    {
        if (Interlocked.Exchange(ref _disconnectNotified, 1) == 0)
        {
            Disconnected?.Invoke();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            await DisconnectAsync();
        }
        finally
        {
            _shutdown.Cancel();
            _commandSignal.Release();

            await _commandWorker;

            _shutdown.Dispose();
            _commandSignal.Dispose();
        }
    }
}
