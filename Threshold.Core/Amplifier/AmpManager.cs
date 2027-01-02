using Threshold.Core.Abstractions;
using Threshold.Core.Bluetooth;
using Threshold.Core.Models.Amplifier;
using Threshold.Core.Models.Bluetooth;
namespace Threshold.Core.Amplifier;

public sealed partial class AmpManager : IAsyncDisposable
{
    private readonly BTManager _BTManager;
    private readonly IAmpConfigurationProvider _configurationProvider;

    private bool _disposed;

    public EAmpConnectionState CurrentState { get; private set; } = EAmpConnectionState.Disconnected;

    public string? ConnectedAmpType { get; private set; }

    public event Action<EAmpConnectionState>? StateChanged;

    public event Action<BTReceivedData>? DataReceived;

    public AmpManager(BTManager BTManager, IAmpConfigurationProvider configurationProvider)
    {
        _BTManager = BTManager;
        _configurationProvider = configurationProvider;

        _BTManager.DataReceived += OnDataReceived;
        _BTManager.Disconnected += OnDisconnected;
    }

    public Task<IReadOnlyList<DiscoveredBluetoothDevice>> ScanBLEAsync(CancellationToken cancellationToken = default)
    {
        return _BTManager.ScanBLEAsync(cancellationToken);
    }

    public Task<IReadOnlyList<DiscoveredBluetoothDevice>> ScanClassicAsync(CancellationToken cancellationToken = default)
    {
        return _BTManager.ScanClassicAsync(cancellationToken);
    }

    public async Task ConnectBLEAsync(string ampType, string deviceIdentifier, int? requestedMTU = null, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var config = await _configurationProvider.GetRawConfigAsync(ampType, cancellationToken);

        if (config is null)
        {
            throw new InvalidOperationException($"No configuration exists for amp type {ampType}.");
        }

        var services = config.Value.GetProperty("services");
        var MIDIService = services.EnumerateArray().FirstOrDefault(service => service.GetProperty("serviceType").GetString() == "midi");

        if (MIDIService.ValueKind == System.Text.Json.JsonValueKind.Undefined)
        {
            throw new InvalidOperationException($"Amp type {ampType} has no MIDI service.");
        }

        var serviceUUID = Guid.Parse(MIDIService.GetProperty("serviceUUID").GetString()!);
        var notifyUUID = Guid.Parse(MIDIService.GetProperty("notifyUUID").GetString()!);
        var writeWithResponseUUID = Guid.Parse(MIDIService.GetProperty("writeWithResponseUUID").GetString()!);
        var writeWithoutResponseUUID = Guid.Parse(MIDIService.GetProperty("writeWithoutResponseUUID").GetString()!);

        SetState(EAmpConnectionState.Connecting);

        try
        {
            await _BTManager.ConnectBLEAsync(deviceIdentifier, serviceUUID, notifyUUID, writeWithResponseUUID, writeWithoutResponseUUID, requestedMTU, cancellationToken);

            ConnectedAmpType = ampType;

            SetState(EAmpConnectionState.Connected);
        }
        catch
        {
            ConnectedAmpType = null;

            SetState(EAmpConnectionState.Disconnected);

            throw;
        }
    }

    public async Task ConnectClassicAsync(string ampType, string deviceIdentifier, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        SetState(EAmpConnectionState.Connecting);

        try
        {
            await _BTManager.ConnectClassicAsync(deviceIdentifier, cancellationToken);

            ConnectedAmpType = ampType;

            SetState(EAmpConnectionState.Connected);
        }
        catch
        {
            ConnectedAmpType = null;

            SetState(EAmpConnectionState.Disconnected);

            throw;
        }
    }

    public void SendMessage(string commandID, string hexValue, bool priority = false, bool withResponse = true)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (CurrentState != EAmpConnectionState.Connected)
        {
            throw new InvalidOperationException("No amp is connected.");
        }

        var data = Convert.FromHexString(hexValue.Replace(" ", "", StringComparison.Ordinal));
        var command = new BTCommand(commandID, data, null, withResponse);

        _BTManager.SendWriteCommand(command, priority);
    }

    public async Task DisconnectAsync()
    {
        if (CurrentState == EAmpConnectionState.Disconnected)
        {
            return;
        }

        SetState(EAmpConnectionState.Disconnecting);

        try
        {
            await _BTManager.DisconnectAsync();
        }
        finally
        {
            // Clear the state even when the transport fails, so the next connect or dispose is not blocked.
            ConnectedAmpType = null;

            SetState(EAmpConnectionState.Disconnected);
        }
    }

    private void OnDataReceived(BTReceivedData data)
    {
        DataReceived?.Invoke(data);
    }

    private void OnDisconnected()
    {
        ConnectedAmpType = null;

        SetState(EAmpConnectionState.Disconnected);
    }

    private void SetState(EAmpConnectionState state)
    {
        if (CurrentState == state)
        {
            return;
        }

        CurrentState = state;

        StateChanged?.Invoke(state);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        // Set before the first await so a second DisposeAsync returns instead of running the teardown again.
        _disposed = true;

        try
        {
            await DisconnectAsync();
        }
        finally
        {
            _BTManager.DataReceived -= OnDataReceived;
            _BTManager.Disconnected -= OnDisconnected;

            await _BTManager.DisposeAsync();
        }
    }
}
