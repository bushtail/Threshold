using Threshold.Core.Models;
using Threshold.Core.Models.Presets;
namespace Threshold.Core.Abstractions;

public interface IPresetsManager
{
    Preset? ActivePreset { get; }
    int ActivePresetIndex { get; }

    Task<IReadOnlyList<Preset>> GetAmpPresetsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Preset>> GetLocalPresetsAsync(CancellationToken cancellationToken = default);

    Task SetActivePresetAsync(int index, EValueSource source, CancellationToken cancellationToken = default);

    Task SelectNextPresetAsync(EValueSource source, CancellationToken cancellationToken = default);

    Task SelectPreviousPresetAsync(EValueSource source, CancellationToken cancellationToken = default);

    Task SaveToLocalLibraryAsync(Preset preset, CancellationToken cancellationToken = default);

    Task DeleteFromLocalLibraryAsync(string clientPresetId, CancellationToken cancellationToken = default);
}