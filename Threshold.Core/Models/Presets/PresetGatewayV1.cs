using System.Globalization;
using Threshold.Core.Utilities;
namespace Threshold.Core.Models.Presets;

public sealed class PresetGatewayV1
{
    public string PresetName { get; set; }
    public string? DateModified { get; set; }
    public List<Device> Devices { get; set; } = [];

    public PresetGatewayV1(string presetName)
    {
        PresetName = presetName;
    }

    public sealed class Device
    {
        public string DeviceType { get; }
        public int DeviceIndex { get; }
        public string DeviceName { get; }
        public bool IsOn { get; }
        public List<Parameter> Parameters { get; set; } = [];

        public Device(string deviceType, int deviceIndex, string deviceName, bool isOn)
        {
            DeviceType = deviceType;
            DeviceIndex = deviceIndex;
            DeviceName = deviceName;
            IsOn = isOn;
        }

        public Parameter? GetParameter(string midiCode)
        {
            foreach (var parameter in Parameters)
            {
                var decimalCode = int.Parse(parameter.MidiCode, CultureInfo.InvariantCulture);

                if (string.Equals(midiCode, decimalCode.HexPair(), StringComparison.OrdinalIgnoreCase))
                {
                    return parameter;
                }
            }

            return null;
        }
    }

    public sealed record Parameter(string ParameterName, string MidiCode, float Value);
}