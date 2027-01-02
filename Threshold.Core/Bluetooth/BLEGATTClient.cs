using InTheHand.Bluetooth;
using Threshold.Core.Abstractions;
namespace Threshold.Core.Bluetooth;

public sealed class BLEGATTClient : IBLEGATTClient
{
    private BluetoothDevice? _device;
    private GattCharacteristic? _notificationCharacteristic;
    private int _disconnectNotified;

    public bool IsConnected => _device?.Gatt.IsConnected == true;

    public event Action<Guid, byte[]>? NotificationReceived;

    public event Action? Disconnected;

    public async Task ConnectAsync(string deviceIdentifier, CancellationToken cancellationToken = default)
    {
        if (_device is not null)
        {
            throw new InvalidOperationException("A BLE connection is already open.");
        }

        var device = await BluetoothDevice.FromIdAsync(deviceIdentifier).WaitAsync(cancellationToken) ?? throw new InvalidOperationException("BLE device was not found.");

        _device = device;
        _disconnectNotified = 0;

        try
        {
            device.GattServerDisconnected += OnGATTServerDisconnected;

            await device.Gatt.ConnectAsync().WaitAsync(cancellationToken);
        }
        catch
        {
            await DisconnectAsync();

            throw;
        }
    }

    public async Task<IReadOnlyList<Guid>> DiscoverServiceUUIDsAsync(CancellationToken cancellationToken = default)
    {
        var device = GetConnectedDevice();
        var services = await device.Gatt.GetPrimaryServicesAsync().WaitAsync(cancellationToken);

        return services.Select(service => (Guid)service.Uuid).ToArray();
    }

    public async Task EnableNotificationsAsync(Guid serviceUUID, Guid characteristicUUID, CancellationToken cancellationToken = default)
    {
        var characteristic = await GetCharacteristicAsync(serviceUUID, characteristicUUID, cancellationToken);

        if (_notificationCharacteristic is not null)
        {
            _notificationCharacteristic.CharacteristicValueChanged -= OnCharacteristicValueChanged;

            await _notificationCharacteristic.StopNotificationsAsync().WaitAsync(cancellationToken);
        }

        _notificationCharacteristic = characteristic;
        _notificationCharacteristic.CharacteristicValueChanged += OnCharacteristicValueChanged;

        try
        {
            await _notificationCharacteristic.StartNotificationsAsync().WaitAsync(cancellationToken);
        }
        catch
        {
            _notificationCharacteristic.CharacteristicValueChanged -= OnCharacteristicValueChanged;
            _notificationCharacteristic = null;

            throw;
        }
    }

    public async Task WriteAsync(Guid serviceUUID, Guid characteristicUUID, ReadOnlyMemory<byte> data, bool withResponse, CancellationToken cancellationToken = default)
    {
        var characteristic = await GetCharacteristicAsync(serviceUUID, characteristicUUID, cancellationToken);
        var bytes = data.ToArray();

        if (withResponse)
        {
            await characteristic.WriteValueWithResponseAsync(bytes).WaitAsync(cancellationToken);

            return;
        }

        await characteristic.WriteValueWithoutResponseAsync(bytes).WaitAsync(cancellationToken);
    }

    public async Task<int> RequestMTUAsync(int requestedMTU, CancellationToken cancellationToken = default)
    {
        var device = GetConnectedDevice();

        if (OperatingSystem.IsAndroid())
        {
            await device.Gatt.RequestMtuAsync(requestedMTU).WaitAsync(cancellationToken);
        }

        return device.Gatt.Mtu > 0 ? device.Gatt.Mtu : 23;
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        var device = _device;

        if (device is null)
        {
            return;
        }

        _device = null;

        var characteristic = _notificationCharacteristic;

        _notificationCharacteristic = null;

        try
        {
            if (characteristic is not null)
            {
                characteristic.CharacteristicValueChanged -= OnCharacteristicValueChanged;

                // Stopping notifications on a dead link can fail; the device must still be released.
                if (device.Gatt.IsConnected)
                {
                    await characteristic.StopNotificationsAsync().WaitAsync(cancellationToken);
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A failed stop on a dropped link must not prevent releasing the device below.
        }
        finally
        {
            device.GattServerDisconnected -= OnGATTServerDisconnected;

            try
            {
                device.Gatt.Disconnect();
            }
            finally
            {
                device.Dispose();

                NotifyDisconnected();
            }
        }
    }

    private BluetoothDevice GetConnectedDevice()
    {
        if (_device?.Gatt.IsConnected != true)
        {
            throw new InvalidOperationException("The BLE device is disconnected.");
        }

        return _device;
    }

    private async Task<GattCharacteristic> GetCharacteristicAsync(Guid serviceUUID, Guid characteristicUUID, CancellationToken cancellationToken)
    {
        var device = GetConnectedDevice();
        var service = await device.Gatt.GetPrimaryServiceAsync(serviceUUID).WaitAsync(cancellationToken);

        if (service is null)
        {
            throw new InvalidOperationException($"BLE service {serviceUUID} was not found.");
        }

        var characteristic = await service.GetCharacteristicAsync(characteristicUUID).WaitAsync(cancellationToken);

        return characteristic ?? throw new InvalidOperationException($"BLE characteristic {characteristicUUID} was not found.");
    }

    private void OnCharacteristicValueChanged(object? sender, GattCharacteristicValueChangedEventArgs args)
    {
        if (sender is not GattCharacteristic characteristic || args.Error is not null || args.Value is null)
        {
            return;
        }

        NotificationReceived?.Invoke(characteristic.Uuid, args.Value);
    }

    private void OnGATTServerDisconnected(object? sender, EventArgs args)
    {
        var characteristic = _notificationCharacteristic;

        _notificationCharacteristic = null;

        if (characteristic is not null)
        {
            characteristic.CharacteristicValueChanged -= OnCharacteristicValueChanged;
        }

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
        await DisconnectAsync();
    }
}
