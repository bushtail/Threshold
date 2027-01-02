using System.Globalization;
using Threshold.Core.Abstractions;
using Threshold.Core.Models.Amplifier;
namespace Threshold.Core.Presets;

public sealed class PresetControlDataCodec
{
    private static readonly Dictionary<string, EffectField> Effects = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PEDAL"] = new(p => (p.PedalState, p.PedalType), (p, enabled, id) => (p.PedalState, p.PedalType) = (enabled, id)),
        ["PRE_AMP"] = new(p => (p.PreAmpState, p.PreAmpType), (p, enabled, id) => (p.PreAmpState, p.PreAmpType) = (enabled, id)),
        ["MODULATION"] = new(p => (p.ModulationState, p.ModulationType), (p, enabled, id) => (p.ModulationState, p.ModulationType) = (enabled, id)),
        ["DELAY"] = new(p => (p.DelayState, p.DelayType), (p, enabled, id) => (p.DelayState, p.DelayType) = (enabled, id)),
        ["REVERB"] = new(p => (p.ReverbState, p.ReverbType), (p, enabled, id) => (p.ReverbState, p.ReverbType) = (enabled, id)),
        ["POWER_AMP"] = new(p => (p.PowerAmpState, p.PowerAmpType), (p, enabled, id) => (p.PowerAmpState, p.PowerAmpType) = (enabled, id)),
        ["CABINET"] = new(p => (p.CabinetState, p.CabinetType), (p, enabled, id) => (p.CabinetState, p.CabinetType) = (enabled, id))
    };

    private static readonly Dictionary<string, ParameterField> Parameters = new(StringComparer.OrdinalIgnoreCase)
    {
        ["46"] = new(p => p.Gain, (p, value) => p.Gain = value),
        ["47"] = new(p => p.Bass, (p, value) => p.Bass = value),
        ["48"] = new(p => p.Middle, (p, value) => p.Middle = value),
        ["49"] = new(p => p.Treble, (p, value) => p.Treble = value),
        ["4A"] = new(p => p.Volume, (p, value) => p.Volume = value),
        ["4D"] = new(p => p.PedalParameter1, (p, value) => p.PedalParameter1 = value),
        ["4E"] = new(p => p.PedalParameter2, (p, value) => p.PedalParameter2 = value),
        ["4F"] = new(p => p.PedalParameter3, (p, value) => p.PedalParameter3 = value),
        ["50"] = new(p => p.PedalParameter4, (p, value) => p.PedalParameter4 = value),
        ["53"] = new(p => p.PreAmpThreshold, (p, value) => p.PreAmpThreshold = value),
        ["5A"] = new(p => p.ModulationParameter1, (p, value) => p.ModulationParameter1 = value),
        ["57"] = new(p => p.ModulationParameter2, (p, value) => p.ModulationParameter2 = value),
        ["59"] = new(p => p.ModulationParameter3, (p, value) => p.ModulationParameter3 = value),
        ["66"] = new(p => p.ModulationParameter4, (p, value) => p.ModulationParameter4 = value),
        ["1F|3F"] = new(p => p.DelayTime, (p, value) => p.DelayTime = value),
        ["69"] = new(p => p.DelayParameter2, (p, value) => p.DelayParameter2 = value),
        ["6A"] = new(p => p.DelayParameter3, (p, value) => p.DelayParameter3 = value),
        ["6B"] = new(p => p.DelayParameter4, (p, value) => p.DelayParameter4 = value),
        ["6E"] = new(p => p.ReverbParameter1, (p, value) => p.ReverbParameter1 = value),
        ["6F"] = new(p => p.ReverbParameter2, (p, value) => p.ReverbParameter2 = value),
        ["70"] = new(p => p.ReverbParameter3, (p, value) => p.ReverbParameter3 = value),
        ["71"] = new(p => p.ReverbParameter4, (p, value) => p.ReverbParameter4 = value),
        ["76"] = new(p => p.PowerAmpParameter1, (p, value) => p.PowerAmpParameter1 = value),
        ["77"] = new(p => p.PowerAmpParameter2, (p, value) => p.PowerAmpParameter2 = value)
    };

    private readonly IAmpConfigurationProvider _configurationProvider;

    public PresetControlDataCodec(IAmpConfigurationProvider configurationProvider)
    {
        ArgumentNullException.ThrowIfNull(configurationProvider);

        _configurationProvider = configurationProvider;
    }

    public async Task<string> EncodeAsync(AmpPreset preset, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preset);

        var ampType = preset.AmpType.ToUpperInvariant();
        var deviceGroups = await LoadDeviceGroupsAsync(ampType, cancellationToken);
        var sections = new List<(int Index, string Text)>();

        foreach (var (type, devices) in deviceGroups)
        {
            var effect = GetEffectField(type);
            var (enabled, id) = effect.Read(preset);
            var device = FindDevice(devices, type, id);
            var fields = new List<string> { type, enabled ? "1" : "0", device.DeviceIdMidiCode.ToUpperInvariant() };

            foreach (var parameter in device.Parameters.OrderBy(parameter => parameter.ParameterIndex))
            {
                var field = GetParameterField(parameter.MidiCode);
                var midiValue = field.Read(preset);
                var value = ToDisplayedValue(midiValue, parameter);

                fields.Add(FormatDisplayedValue(value, midiValue, parameter));
            }

            sections.Add((device.DeviceIndex, string.Join(",", fields)));
        }

        var body = string.Join("|", sections.OrderBy(section => section.Index).Select(section => section.Text));

        return $"{ampType}:{body}";
    }

    public async Task<AmpPreset> DecodeAsync(string controlData, string presetName, int slotIndex, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(controlData);
        ArgumentNullException.ThrowIfNull(presetName);
        ArgumentOutOfRangeException.ThrowIfNegative(slotIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slotIndex, 127);

        var separator = controlData.IndexOf(':');

        if (separator <= 0 || separator == controlData.Length - 1)
        {
            throw new FormatException("Expected an amp type followed by at least one device section.");
        }

        var ampType = controlData[..separator].ToUpperInvariant();
        var deviceGroups = await LoadDeviceGroupsAsync(ampType, cancellationToken);
        var preset = new AmpPreset(presetName, slotIndex, ampType);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var section in controlData[(separator + 1)..].Split('|'))
        {
            var fields = section.Split(',');

            if (fields.Length < 3 || fields[1] is not ("0" or "1"))
            {
                throw new FormatException($"Invalid preset device section '{section}'.");
            }

            var type = fields[0].ToUpperInvariant();

            if (!seen.Add(type) || !deviceGroups.TryGetValue(type, out var devices))
            {
                throw new FormatException($"Unknown or duplicate device type '{type}'.");
            }

            var device = FindDevice(devices, type, fields[2]);
            var parameters = device.Parameters.OrderBy(parameter => parameter.ParameterIndex).ToArray();

            if (fields.Length - 3 > parameters.Length)
            {
                throw new FormatException($"Too many parameter values for '{type}'.");
            }

            GetEffectField(type).Write(preset, fields[1] == "1", device.DeviceIdMidiCode.ToUpperInvariant());

            for (var index = 0; index < parameters.Length; index++)
            {
                var parameter = parameters[index];
                var field = GetParameterField(parameter.MidiCode);
                var value = parameter.Value;

                if (index + 3 < fields.Length)
                {
                    var text = fields[index + 3];

                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var displayedValue) || !double.IsFinite(displayedValue))
                    {
                        throw new FormatException($"Invalid parameter value '{text}' for '{type}'.");
                    }

                    value = ToMIDIValue(displayedValue, parameter);
                }

                field.Write(preset, value);
            }
        }

        return preset;
    }

    private async Task<IReadOnlyDictionary<string, IReadOnlyList<AmpDevice>>> LoadDeviceGroupsAsync(string ampType, CancellationToken cancellationToken)
    {
        var groups = await _configurationProvider.GetDevicesAsync(ampType, cancellationToken);

        if (groups.Count == 0)
        {
            throw new InvalidOperationException($"No devices are configured for amp type '{ampType}'.");
        }

        return groups;
    }

    private static AmpDevice FindDevice(IReadOnlyList<AmpDevice> devices, string type, string id)
    {
        var device = devices.FirstOrDefault(device => string.Equals(device.DeviceIdMidiCode, id, StringComparison.OrdinalIgnoreCase));

        return device ?? throw new FormatException($"Unknown device ID '{id}' for '{type}'.");
    }

    private static double ToDisplayedValue(int value, AmpParameter parameter)
    {
        var range = (double)parameter.MaxValue - parameter.MinValue;
        var normalized = range == 0 ? 0 : (value - parameter.MinValue) / range;
        var displayedRange = (double)parameter.MaxDisplayedValue - parameter.MinDisplayedValue;

        return parameter.MinDisplayedValue + Math.Clamp(normalized, 0, 1) * displayedRange;
    }

    private static int ToMIDIValue(double value, AmpParameter parameter)
    {
        var displayedRange = (double)parameter.MaxDisplayedValue - parameter.MinDisplayedValue;
        var normalized = displayedRange == 0 ? 0 : (value - parameter.MinDisplayedValue) / displayedRange;
        var range = (double)parameter.MaxValue - parameter.MinValue;
        var offset = Math.Round(Math.Clamp(normalized, 0, 1) * range, MidpointRounding.ToEven);

        return parameter.MinValue + (int)offset;
    }

    private static string FormatDisplayedValue(double value, int midiValue, AmpParameter parameter)
    {
        var text = parameter.DecimalPlaces <= 0
            ? Math.Round(value, MidpointRounding.ToEven).ToString(CultureInfo.InvariantCulture)
            : value.ToString($"F{parameter.DecimalPlaces}", CultureInfo.InvariantCulture);

        // Keep the configured format when the decoder maps it back to the same MIDI value; otherwise write full precision.
        if (ToMIDIValue(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture), parameter) == midiValue)
        {
            return text;
        }

        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static EffectField GetEffectField(string type)
    {
        return Effects.TryGetValue(type, out var field) ? field : throw new NotSupportedException($"Unsupported device type '{type}'.");
    }

    private static ParameterField GetParameterField(string MIDICode)
    {
        return Parameters.TryGetValue(MIDICode, out var field) ? field : throw new NotSupportedException($"Unsupported MIDI parameter '{MIDICode}'.");
    }

    private sealed record EffectField(Func<AmpPreset, (bool Enabled, string Id)> Read, Action<AmpPreset, bool, string> Write);

    private sealed record ParameterField(Func<AmpPreset, int> Read, Action<AmpPreset, int> Write);
}
