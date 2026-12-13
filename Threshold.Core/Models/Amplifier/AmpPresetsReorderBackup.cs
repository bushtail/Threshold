namespace Threshold.Core.Models.Amplifier;

public sealed class AmpPresetsReorderBackup
{
    public long ReorderId { get; }
    public long BackupId { get; private set; }
    public AmpPresetsBackup? Backup { get; private set; }
    public string AmpType { get; }
    public string AmpSerialNumber { get; }

    public AmpPresetsReorderBackup(long reorderId, AmpPresetsBackup backup, string ampType, string ampSerialNumber)
    {
        ArgumentNullException.ThrowIfNull(backup);

        ReorderId = reorderId;
        Backup = backup;
        BackupId = backup.BackupId;
        AmpType = ampType;
        AmpSerialNumber = ampSerialNumber;
    }

    public AmpPresetsReorderBackup(long reorderId, long backupId, string ampType, string ampSerialNumber)
    {
        ReorderId = reorderId;
        BackupId = backupId;
        AmpType = ampType;
        AmpSerialNumber = ampSerialNumber;
    }

    public void SetBackup(AmpPresetsBackup backup)
    {
        ArgumentNullException.ThrowIfNull(backup);

        Backup = backup;
        BackupId = backup.BackupId;
    }
}
