namespace Threshold.Core.Models.Amplifier;

public sealed record StoredReorderBackup(long ReorderID, long BackupID, string AmpType, string DeviceSerial);
