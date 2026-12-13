using Threshold.Core.Models.Bluetooth;
namespace Threshold.Core.Bluetooth;

public sealed class BTManager : IAsyncDisposable
{
    private static readonly Guid SerialPortServiceUUID = Guid.Parse("00001101-0000-1000-8000-00805F9B34FB");

    private readonly BTScanner _scanner = new();
    private readonly BTCommandQueue _commands = new();
    private readonly SemaphoreSlim _commandSignal = new(0);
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

        await DisconnectAsync();

        var transport = new BLETransport(new BLEGATTClient(), serviceUUID, notifyUUID, writeWithResponseUUID, writeWithoutResponseUUID);

        transport.DataReceived += OnBLEDataReceived;
        transport.Disconnected += OnDisconnected;

        try
        {
            await transport.ConnectAsync(deviceIdentifier, requestedMTU, cancellationToken);

            _BLETransport = transport;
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

    public async Task ConnectClassicAsync(string deviceIdentifier, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await DisconnectAsync();

        var classic = new BTClassic();

        try
        {
            var stream = await classic.ConnectAsync(deviceIdentifier, SerialPortServiceUUID, cancellationToken);

            _classic = classic;
            _classicStream = stream;
            _classicReadCancellation = new CancellationTokenSource();
            _disconnectNotified = 0;
            _classicReadTask = ReadClassicAsync(stream, _classicReadCancellation.Token);
        }
        catch
        {
            await classic.DisposeAsync();

            throw;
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
        _commands.Clear();

        _classicReadCancellation?.Cancel();

        var BLETransport = _BLETransport;
        var classic = _classic;
        var readTask = _classicReadTask;

        _BLETransport = null;
        _classic = null;
        _classicStream = null;
        _classicReadTask = null;

        if (BLETransport is not null)
        {
            BLETransport.DataReceived -= OnBLEDataReceived;
            BLETransport.Disconnected -= OnDisconnected;

            await BLETransport.DisposeAsync();
        }

        if (classic is not null)
        {
            await classic.DisposeAsync();
        }

        if (readTask is not null)
        {
            await readTask;
        }

        _classicReadCancellation?.Dispose();

        _classicReadCancellation = null;

        NotifyDisconnected();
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
                        if (_BLETransport is not null)
                        {
                            await _BLETransport.WriteAsync(command.Data, command.WithResponse, cancellationToken);

                            continue;
                        }

                        if (_classicStream is not null)
                        {
                            await _classicStream.WriteAsync(command.Data, cancellationToken);
                            await _classicStream.FlushAsync(cancellationToken);

                            continue;
                        }

                        throw new InvalidOperationException("No Bluetooth device is connected.");
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        WriteFailed?.Invoke(command, exception);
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

                DataReceived?.Invoke(new BTReceivedData(data, null, EBluetoothConnectionType.Classic));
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
            NotifyDisconnected();
        }
    }

    private void OnBLEDataReceived(BLEDataMessage message)
    {
        DataReceived?.Invoke(new BTReceivedData(message.Data, message.CharacteristicUUID, EBluetoothConnectionType.BLE));
    }

    private void OnDisconnected()
    {
        _commands.Clear();

        NotifyDisconnected();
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

        await DisconnectAsync();

        _shutdown.Cancel();
        _commandSignal.Release();

        await _commandWorker;

        _shutdown.Dispose();
        _commandSignal.Dispose();
    }
}
