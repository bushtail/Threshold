namespace Threshold.Core.Models.Bluetooth;

public sealed record DiscoveredBluetoothDevice(string Identifier, string Name, EBluetoothConnectionType ConnectionType);
