using System.Text.Json;
using Threshold.Core.Models.Amplifier;
namespace Threshold.Core.Abstractions;

public interface IAmpConfigurationProvider
{
    Task<IReadOnlyList<SupportedAmp>> GetSupportedAmpsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AmpConfigModel>> GetAmpModelsAsync(CancellationToken cancellationToken = default);

    Task<AmpConfigModel?> GetAmpModelAsync(int familyId, int modelId, int deviceId, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, IReadOnlyList<AmpDevice>>> GetDevicesAsync(string ampType, CancellationToken cancellationToken = default);

    Task<JsonElement?> GetRawConfigAsync(string ampType, CancellationToken cancellationToken = default);
}