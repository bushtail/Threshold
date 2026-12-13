using System.Text.Json;
using System.Text.Json.Nodes;
using Threshold.Core.Abstractions;
using Threshold.Core.Models.Amplifier;
namespace Threshold.Core.Configuration;

public sealed class AmpConfigurationProvider : IAmpConfigurationProvider
{
    private readonly string _assetsDirectory;
    private readonly string? _overrideDirectory;

    public AmpConfigurationProvider(string assetsDirectory, string? overrideDirectory = null)
    {
        _assetsDirectory = Path.GetFullPath(assetsDirectory);
        _overrideDirectory = overrideDirectory is null ? null : Path.GetFullPath(overrideDirectory);
    }

    public async Task<IReadOnlyList<SupportedAmp>> GetSupportedAmpsAsync(
        CancellationToken cancellationToken = default)
    {
        var path = ResolveFile("supported_amps.json");
        using var document = await ReadJsonAsync(path, cancellationToken);

        return [.. document.RootElement.GetProperty("amp").EnumerateArray().Select(SupportedAmp.FromJson)];
    }

    public async Task<IReadOnlyList<AmpConfigModel>> GetAmpModelsAsync(CancellationToken cancellationToken = default)
    {
        var path = ResolveFile("amp_models.json");
        using var document = await ReadJsonAsync(path, cancellationToken);

        return [.. document.RootElement.EnumerateArray().Select(AmpConfigModel.FromJson)];
    }

    public async Task<AmpConfigModel?> GetAmpModelAsync(int familyId, int modelId, int deviceId, CancellationToken cancellationToken = default)
    {
        var models = await GetAmpModelsAsync(cancellationToken);

        return models.FirstOrDefault(model => model.FamilyId == familyId && model.ModelId == modelId && model.DeviceId == deviceId);
    }

    public async Task<JsonElement?> GetRawConfigAsync(string ampType, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ampType) || ampType != Path.GetFileName(ampType) || ampType.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException("Invalid amp type.", nameof(ampType));
        }

        var path = ResolveFile($"{ampType}.json");
        if (!File.Exists(path))
        {
            return null;
        }

        using var document = await ReadJsonAsync(path, cancellationToken);
        return document.RootElement.Clone();
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<AmpDevice>>> GetDevicesAsync(string ampType, CancellationToken cancellationToken = default)
    {
        var rawConfig = await GetRawConfigAsync(ampType, cancellationToken);
        if (rawConfig is null)
        {
            return new Dictionary<string, IReadOnlyList<AmpDevice>>();
        }

        var config = rawConfig.Value;
        var configAmpType = config.GetProperty("ampType").GetString() ?? throw new JsonException("ampType is missing.");

        var defaults = config.GetProperty("deviceTypes").EnumerateArray().ToDictionary(item => item.GetProperty("type").GetString()!, item => item, StringComparer.Ordinal);

        var groups = new Dictionary<string, List<AmpDevice>>(StringComparer.Ordinal);

        foreach (var item in config.GetProperty("devices").EnumerateArray())
        {
            var typeName = item.GetProperty("type").GetString() ?? throw new JsonException("Device type is missing.");

            defaults.TryGetValue(typeName, out var deviceDefaults);
            var deviceType = ParseDeviceType(typeName);

            var device = new AmpDevice(configAmpType, deviceType, item.GetProperty("deviceIdMidiCode").GetString() ?? "", GetString(deviceDefaults, "stateMidiCode"))
            {
                DeviceName = GetString(item, "fullName") ?? "",
                DeviceShortName = GetString(item, "shortName") ?? "",
                DeviceInfo = GetString(item, "info") ?? "",
                DeviceImage = GetString(item, "deviceImage"),
                SelectTypeMidiCode = GetString(deviceDefaults, "selectTypeMidiCode") ?? "unknown",
                DeviceIndex = GetInt32(deviceDefaults, "index") ?? 1
            };

            if (item.TryGetProperty("parameters", out var parameters))
            {
                foreach (var parameter in parameters.EnumerateArray())
                {
                    var merged = JsonNode.Parse(parameter.GetRawText())!.AsObject();

                    foreach (var key in new[] { "minValue", "maxValue", "minValueDisplayed", "maxValueDisplayed", "controlType", "stepOfValueDisplayed" })
                    {
                        if (!merged.ContainsKey(key) && deviceDefaults.ValueKind == JsonValueKind.Object && deviceDefaults.TryGetProperty(key, out var value))
                        {
                            merged[key] = JsonNode.Parse(value.GetRawText());
                        }
                    }

                    device.Parameters.Add(new AmpParameter(JsonSerializer.SerializeToElement(merged)));
                }

                device.Parameters.Sort( (left, right) => left.ParameterIndex.CompareTo(right.ParameterIndex));
            }

            if (!groups.TryGetValue(typeName, out var devices))
            {
                groups[typeName] = devices = new List<AmpDevice>();
            }

            devices.Add(device);
        }

        return groups.ToDictionary(pair => pair.Key, IReadOnlyList<AmpDevice> (pair) => pair.Value, StringComparer.Ordinal);
    }

    private string ResolveFile(string fileName)
    {
        if (_overrideDirectory is null)
        {
            return fileName == "amp_models.json" ? Path.Combine(_assetsDirectory, fileName) : Path.Combine(_assetsDirectory, "amp_configs", fileName);
        }
        
        var overridePath = Path.Combine(_overrideDirectory, fileName);
        
        if (File.Exists(overridePath))
        {
            return overridePath;
        }

        return fileName == "amp_models.json" ? Path.Combine(_assetsDirectory, fileName) : Path.Combine(_assetsDirectory, "amp_configs", fileName);
    }

    private static async Task<JsonDocument> ReadJsonAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private static string? GetString(JsonElement element, string property) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? GetInt32(JsonElement element, string property) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.TryGetInt32(out var number) ? number : null;

    private static EAmpDeviceType ParseDeviceType(string type) => type switch
    {
        "PEDAL" => EAmpDeviceType.Pedal,
        "PRE_AMP" => EAmpDeviceType.PreAmp,
        "MODULATION" => EAmpDeviceType.Modulation,
        "DELAY" => EAmpDeviceType.Delay,
        "REVERB" => EAmpDeviceType.Reverb,
        "POWER_AMP" => EAmpDeviceType.PowerAmp,
        "CABINET" => EAmpDeviceType.Cabinet,
        _ => EAmpDeviceType.Unknown
    };
}