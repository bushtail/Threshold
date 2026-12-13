namespace Threshold.Core.Bluetooth;

public readonly record struct BLEDataMessage(Guid CharacteristicUUID, byte[] Data);

