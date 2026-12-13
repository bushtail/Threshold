namespace Threshold.Core.Models.Amplifier;

public sealed class AmpPresetsBackup
{
    public long BackupId { get; set; }
    public DateTimeOffset BackupDate { get; }
    public string DeviceModel { get; }
    public string DeviceSerial { get; }
    public string AmpType { get; }
    public int ExpectedPresetsCount { get; }

    public IReadOnlyList<AmpPreset>? Presets { get; set; }

    public AmpPresetsBackup(long backupId, DateTimeOffset backupDate, string deviceModel, string deviceSerial, string ampType, int expectedPresetsCount)
    {
        BackupId = backupId;
        BackupDate = backupDate;
        DeviceModel = deviceModel;
        DeviceSerial = deviceSerial;
        AmpType = ampType;
        ExpectedPresetsCount = expectedPresetsCount;
    }

    public AmpPresetsBackup(long backupId, DateTimeOffset backupDate, string deviceModel, string deviceSerial, string ampType, IReadOnlyList<AmpPreset> presets) : this(backupId, backupDate, deviceModel, deviceSerial, ampType, presets.Count)
    {
        Presets = presets;
    }
}