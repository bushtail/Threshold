using InTheHand.Net.Sockets;
using Threshold.Core.Models.Bluetooth;
using BluetoothAPI = InTheHand.Bluetooth.Bluetooth;

namespace Threshold.Core.Bluetooth;

public sealed class BTScanner
{
    public async Task<IReadOnlyList<DiscoveredBluetoothDevice>> ScanBLEAsync(CancellationToken cancellationToken = default)
    {
        var devices = await BluetoothAPI.ScanForDevicesAsync(null, cancellationToken);

        return devices.Select(device => new DiscoveredBluetoothDevice(device.Id, device.Name, EBluetoothConnectionType.BLE)).ToArray();
    }

    public async Task<IReadOnlyList<DiscoveredBluetoothDevice>> ScanClassicAsync(CancellationToken cancellationToken = default)
    {
        using var client = new BluetoothClient();

        var devices = new List<DiscoveredBluetoothDevice>();

        await foreach (var device in client.DiscoverDevicesAsync(cancellationToken))
        {
            devices.Add(new DiscoveredBluetoothDevice(device.DeviceAddress.ToString(), device.DeviceName, EBluetoothConnectionType.Classic));
        }

        return devices;
    }
}
