using Threshold.Core.Models.Amplifier;
using Threshold.Core.Models.Presets;
namespace Threshold.Core.Abstractions;

public interface IAmpRepository
{
    Task<IReadOnlyList<StoredAmp>> GetKnownAmpsAsync(CancellationToken cancellationToken = default);

    Task SaveKnownAmpAsync(StoredAmp amp, CancellationToken cancellationToken = default);

    Task<bool> RemoveKnownAmpAsync(string serialNumber, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StoredPreset>> GetPresetsAsync(string? ampType = null, CancellationToken cancellationToken = default);

    Task SavePresetAsync(StoredPreset preset, CancellationToken cancellationToken = default);

    Task<bool> RemovePresetAsync(string presetID, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StoredAmpBackup>> GetBackupsAsync(string? deviceSerial = null, CancellationToken cancellationToken = default);

    Task<long> SaveBackupAsync(StoredAmpBackup backup, CancellationToken cancellationToken = default);

    Task<bool> RemoveBackupAsync(long backupID, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StoredReorderBackup>> GetReorderBackupsAsync(string deviceSerial, CancellationToken cancellationToken = default);

    Task<long> SaveReorderBackupAsync(StoredReorderBackup backup, CancellationToken cancellationToken = default);

    Task<bool> RemoveReorderBackupAsync(long reorderID, CancellationToken cancellationToken = default);
}
