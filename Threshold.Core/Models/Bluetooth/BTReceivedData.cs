namespace Threshold.Core.Models.Bluetooth;

public sealed record BTReceivedData(byte[] Data, Guid? CharacteristicUUID, EBluetoothConnectionType ConnectionType);
