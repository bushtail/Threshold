using Threshold.Core.Abstractions;
using Threshold.Core.Models.Amplifier;
namespace Threshold.Core.Presets;

public sealed class PresetsManager
{
    // Key in Exception.Data that carries the reorder ID when ReorderAsync fails after saving its recovery row.
    public const string ReorderIdDataKey = "ReorderID";

    private readonly IAmpRepository _repository;
    private readonly PresetControlDataCodec _codec;
    private readonly SemaphoreSlim _ampOperation = new(1, 1);

    public PresetsManager(IAmpRepository repository, PresetControlDataCodec codec)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(codec);

        _repository = repository;
        _codec = codec;
    }

    public Task<IReadOnlyList<StoredPreset>> GetLibraryAsync(string? ampType = null, CancellationToken cancellationToken = default)
    {
        return _repository.GetPresetsAsync(ampType, cancellationToken);
    }

    public async Task<StoredPreset> SaveToLibraryAsync(AmpPreset preset, string? description = null, string? imageFileName = null, string? presetID = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preset);

        var controlData = await _codec.EncodeAsync(preset, cancellationToken);
        var id = presetID ?? Guid.NewGuid().ToString("D");
        var storedPreset = new StoredPreset(id, preset.AmpType, preset.PresetName, description, controlData, imageFileName, DateTimeOffset.UtcNow);

        await _repository.SavePresetAsync(storedPreset, cancellationToken);

        return storedPreset;
    }

    public Task<bool> RemoveFromLibraryAsync(string presetID, CancellationToken cancellationToken = default)
    {
        return _repository.RemovePresetAsync(presetID, cancellationToken);
    }

    public async Task RecallFromLibraryAsync(ConnectedAmp connection, StoredPreset preset, int slotIndex, CancellationToken cancellationToken = default)
    {
        await _ampOperation.WaitAsync(cancellationToken);

        try
        {
            var ampPreset = await DecodeLibraryPresetAsync(connection, preset, slotIndex, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            connection.Amp.RecallPreset(ampPreset, slotIndex);
        }
        finally
        {
            _ampOperation.Release();
        }
    }

    public async Task StoreFromLibraryAsync(ConnectedAmp connection, StoredPreset preset, int slotIndex, CancellationToken cancellationToken = default)
    {
        await _ampOperation.WaitAsync(cancellationToken);

        try
        {
            var ampPreset = await DecodeLibraryPresetAsync(connection, preset, slotIndex, cancellationToken);

            await WriteSlotAsync(connection, ampPreset, slotIndex, cancellationToken);
        }
        finally
        {
            _ampOperation.Release();
        }
    }

    public Task<IReadOnlyList<StoredAmpBackup>> GetBackupsAsync(string? deviceSerial = null, CancellationToken cancellationToken = default)
    {
        return _repository.GetBackupsAsync(deviceSerial, cancellationToken);
    }

    public async Task<StoredAmpBackup> BackupAsync(ConnectedAmp connection, CancellationToken cancellationToken = default)
    {
        await _ampOperation.WaitAsync(cancellationToken);

        try
        {
            return await CaptureBackupAsync(connection, cancellationToken);
        }
        finally
        {
            _ampOperation.Release();
        }
    }

    public async Task RestoreAsync(ConnectedAmp connection, StoredAmpBackup backup, CancellationToken cancellationToken = default)
    {
        await _ampOperation.WaitAsync(cancellationToken);

        try
        {
            var presets = ValidateBackup(connection, backup);

            for (var slotIndex = 0; slotIndex < presets.Length; slotIndex++)
            {
                await WriteSlotAsync(connection, presets[slotIndex], slotIndex, cancellationToken);
            }
        }
        finally
        {
            _ampOperation.Release();
        }
    }

    // sourceSlotByDestination[0] is the old slot whose preset should move to slot 0.
    // The original presets are saved before the first slot is written.
    public async Task<StoredReorderBackup?> ReorderAsync(ConnectedAmp connection, IReadOnlyList<int> sourceSlotByDestination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(sourceSlotByDestination);

        var order = sourceSlotByDestination.ToArray();
        var slotCount = connection.Amp.AvailablePresets;

        ValidateOrder(order, slotCount);

        if (order.Select((source, destination) => source == destination).All(unchanged => unchanged))
        {
            return null;
        }

        await _ampOperation.WaitAsync(cancellationToken);

        try
        {
            var backup = await CaptureBackupAsync(connection, cancellationToken);
            var reorderBackup = new StoredReorderBackup(0, backup.BackupID, backup.AmpType, backup.DeviceSerial);
            var reorderID = await _repository.SaveReorderBackupAsync(reorderBackup, cancellationToken);

            try
            {
                for (var destination = 0; destination < order.Length; destination++)
                {
                    var source = order[destination];

                    if (source == destination)
                    {
                        continue;
                    }

                    await WriteSlotAsync(connection, backup.Presets[source], destination, cancellationToken);
                }
            }
            catch (Exception exception)
            {
                // The amp may be partly reordered. The saved reorder row is kept, and its ID is attached so the caller can call UndoReorderAsync.
                exception.Data[ReorderIdDataKey] = reorderID;

                throw;
            }

            return reorderBackup with { ReorderID = reorderID };
        }
        finally
        {
            _ampOperation.Release();
        }
    }

    // The saved reorder backup is kept if a write fails or the operation is canceled.
    public Task<IReadOnlyList<StoredReorderBackup>> GetReorderBackupsAsync(string deviceSerial, CancellationToken cancellationToken = default)
    {
        return _repository.GetReorderBackupsAsync(deviceSerial, cancellationToken);
    }

    public async Task UndoReorderAsync(ConnectedAmp connection, StoredReorderBackup reorderBackup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(reorderBackup);

        await _ampOperation.WaitAsync(cancellationToken);

        try
        {
            var backups = await _repository.GetBackupsAsync(connection.Info.SerialNumber, cancellationToken);
            var backup = backups.FirstOrDefault(candidate => candidate.BackupID == reorderBackup.BackupID);

            if (backup is null)
            {
                throw new InvalidOperationException("The original preset backup could not be found for this amp.");
            }

            var presets = ValidateBackup(connection, backup);

            for (var slotIndex = 0; slotIndex < presets.Length; slotIndex++)
            {
                await WriteSlotAsync(connection, presets[slotIndex], slotIndex, cancellationToken);
            }

            await _repository.RemoveReorderBackupAsync(reorderBackup.ReorderID, CancellationToken.None);
        }
        finally
        {
            _ampOperation.Release();
        }
    }

    private async Task<AmpPreset> DecodeLibraryPresetAsync(ConnectedAmp connection, StoredPreset preset, int slotIndex, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(preset);

        EnsureAmpType(connection, preset.AmpType);

        var ampPreset = await _codec.DecodeAsync(preset.ControlData, preset.Name, slotIndex, cancellationToken);

        EnsureAmpType(connection, ampPreset.AmpType);

        return ampPreset;
    }

    private async Task<StoredAmpBackup> CaptureBackupAsync(ConnectedAmp connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(connection.Info.SerialNumber);

        var amp = connection.Amp;
        var slotCount = amp.AvailablePresets;

        if (slotCount is < 1 or > 128)
        {
            throw new InvalidOperationException($"The amp reported an invalid preset count of {slotCount}.");
        }

        var presets = new AmpPreset[slotCount];

        for (var slotIndex = 0; slotIndex < presets.Length; slotIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var preset = await amp.ReadIndexedPresetAsync(slotIndex, cancellationToken);

            if (preset.PresetIndex != slotIndex)
            {
                throw new InvalidDataException($"The amp returned slot {preset.PresetIndex} while reading slot {slotIndex}.");
            }

            presets[slotIndex] = preset;
        }

        var backup = new StoredAmpBackup(0, amp.AmpType, connection.Info.SerialNumber, connection.Model?.ModelName, DateTimeOffset.UtcNow, slotCount, presets);
        var backupID = await _repository.SaveBackupAsync(backup, cancellationToken);

        return backup with { BackupID = backupID };
    }

    private static AmpPreset[] ValidateBackup(ConnectedAmp connection, StoredAmpBackup backup)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(backup);

        EnsureAmpType(connection, backup.AmpType);

        if (!string.Equals(connection.Info.SerialNumber, backup.DeviceSerial, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("This backup belongs to a different amp.");
        }

        var slotCount = connection.Amp.AvailablePresets;

        if (slotCount is < 1 or > 128 || backup.ExpectedPresetsCount != slotCount || backup.Presets.Count != slotCount)
        {
            throw new InvalidDataException("The backup must contain every preset slot for this amp.");
        }

        var ordered = backup.Presets.OrderBy(preset => preset.PresetIndex).ToArray();

        for (var slotIndex = 0; slotIndex < ordered.Length; slotIndex++)
        {
            var preset = ordered[slotIndex];

            EnsureAmpType(connection, preset.AmpType);

            if (preset.PresetIndex != slotIndex)
            {
                throw new InvalidDataException("The backup contains missing or duplicate preset slots.");
            }
        }

        return ordered;
    }

    private static void ValidateOrder(int[] order, int slotCount)
    {
        if (slotCount is < 1 or > 128 || order.Length != slotCount)
        {
            throw new ArgumentException("The order must contain one entry for every amp slot.", nameof(order));
        }

        var seen = new bool[slotCount];

        foreach (var slot in order)
        {
            if (slot < 0 || slot >= slotCount || seen[slot])
            {
                throw new ArgumentException("Each source slot must appear exactly once.", nameof(order));
            }

            seen[slot] = true;
        }
    }

    private static async Task WriteSlotAsync(ConnectedAmp connection, AmpPreset preset, int slotIndex, CancellationToken cancellationToken)
    {
        var stored = await connection.Amp.StorePresetAsync(preset, slotIndex, cancellationToken);

        if (!stored)
        {
            throw new IOException($"The amp rejected the write to slot {slotIndex}.");
        }
    }

    private static void EnsureAmpType(ConnectedAmp connection, string ampType)
    {
        if (!string.Equals(connection.Amp.AmpType, ampType, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Preset data for '{ampType}' cannot be used with '{connection.Amp.AmpType}'.");
        }
    }
}
