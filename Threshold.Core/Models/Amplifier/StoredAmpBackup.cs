namespace Threshold.Core.Models.Amplifier;

public sealed record StoredAmpBackup(long BackupID, string AmpType, string DeviceSerial, string? DeviceModel, DateTimeOffset BackupDate, int ExpectedPresetsCount, IReadOnlyList<AmpPreset> Presets);
