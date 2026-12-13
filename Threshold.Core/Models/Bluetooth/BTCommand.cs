namespace Threshold.Core.Models.Bluetooth;

public sealed record BTCommand(string CommandID, byte[] Data, Guid? CharacteristicUUID, bool WithResponse);

