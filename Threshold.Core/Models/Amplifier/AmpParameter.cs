using System.Globalization;
using System.Text.Json;
using Threshold.Core.Abstractions;
using Threshold.Core.Events;
using Threshold.Core.Extensions;
using Threshold.Core.Protocol;
using Threshold.Core.Utilities;
namespace Threshold.Core.Models.Amplifier;

public sealed class AmpParameter
{
    private bool _waitingForSecondByte;
    private int _pendingMsb;

    public string ParameterName { get; }
    public string ParameterDisplayName { get; }
    public EParameterType Type { get; }
    public int ParameterIndex { get; }
    public int DisplayIndex { get; }
    public string MidiCode { get; }

    public int OriginalValue { get; set; }
    public int Value { get; private set; }

    public int MinValue { get; }
    public int MaxValue { get; }
    public float MinDisplayedValue { get; }
    public float MaxDisplayedValue { get; }
    public float? StepDisplayedValue { get; }
    public int DecimalPlaces { get; }
    public string Unit { get; }
    public IReadOnlyList<string> StepCodes { get; }

    public event Action<AmpParameter, int>? ValueChanged;

    public AmpParameter(JsonElement json)
    {
        ParameterName = json.OptStringNullable("name", "unknown") ?? "unknown";

        ParameterDisplayName = json.OptStringNullable("displayName", ParameterName) ?? ParameterName;

        ParameterIndex = json.OptIntNullable("index", 0) ?? 0;
        DisplayIndex = json.OptIntNullable("displayIndex", 0) ?? 0;

        var controlType = json.OptStringNullable("controlType", "UNKNOWN") ?? "UNKNOWN";

        Type = Enum.TryParse<EParameterType>(controlType, ignoreCase: false, out var parsedType) ? parsedType : EParameterType.UNKNOWN;

        MidiCode = json.OptStringNullable("midiCode", "unknown") ?? "unknown";

        MinValue = json.OptIntNullable("minValue", 0) ?? 0;
        var maxValue = json.OptIntNullable("maxValue", 0) ?? 0;

        var minDisplayedValue = GetFloat(json, "minValueDisplayed");
        var maxDisplayedValue = GetFloat(json, "maxValueDisplayed");

        float? stepDisplayedValue = null;
        var decimalPlaces = 0;

        var stepText = json.OptStringNullable("stepOfValueDisplayed");
        if (stepText is not null)
        {
            if (float.TryParse(stepText, NumberStyles.Float, CultureInfo.InvariantCulture, out var step))
            {
                stepDisplayedValue = Math.Clamp(step, minDisplayedValue, maxDisplayedValue);
            }

            var decimalPoint = stepText.IndexOf('.');

            if (decimalPoint >= 0)
            {
                decimalPlaces = stepText.Length - decimalPoint - 1;
            }
        }

        var stepCodesText = json.OptStringNullable("stepCodes");
        IReadOnlyList<string> stepCodes = [];

        var value = maxValue / 2;

        if (stepCodesText is not null)
        {
            stepCodes = stepCodesText.Split(',');
            maxValue = stepCodes.Count - 1;
            minDisplayedValue = 1;
            maxDisplayedValue = stepCodes.Count;
            value = 0;
        }

        MaxValue = maxValue;
        MinDisplayedValue = minDisplayedValue;
        MaxDisplayedValue = maxDisplayedValue;
        StepDisplayedValue = stepDisplayedValue;
        DecimalPlaces = decimalPlaces;
        StepCodes = stepCodes;
        Value = value;
        OriginalValue = value;
        Unit = json.OptStringNullable("unit", "") ?? "";
    }

    /// <param name="controller">
    /// Controller number of the incoming Bluetooth byte. Used to pair MSB/LSB for two-byte parameters.
    /// When null, bytes alternate MSB then LSB.
    /// </param>
    public void SetValue(int newValue, EValueSource source, IAmpManager ampManager, IEventBus eventBus, bool isOriginalValue = false, byte? controller = null)
    {
        switch (source)
        {
            case EValueSource.App:
            {
                _waitingForSecondByte = false;
                Value = Math.Clamp(newValue, MinValue, MaxValue);

                if (isOriginalValue)
                {
                    OriginalValue = Value;
                }

                SendMidiValue(ampManager);
                break;
            }

            case EValueSource.Bluetooth:
            {
                if (MidiCode.Contains('|'))
                {
                    if (!TryAssembleTwoByteValue(newValue, controller))
                    {
                        return;
                    }
                }
                else
                {
                    Value = Math.Clamp(newValue, MinValue, MaxValue);
                }

                if (isOriginalValue)
                {
                    OriginalValue = Value;
                }

                ValueChanged?.Invoke(this, Value);
                break;
            }

            case EValueSource.Ignore:
            {
                _waitingForSecondByte = false;

                if (isOriginalValue)
                {
                    OriginalValue = Value;
                }

                Value = Math.Clamp(newValue, MinValue, MaxValue);
                break;
            }
        }

        if (source != EValueSource.Ignore)
        {
            eventBus.SendEvent(GatewayEvents.ControlChanged, this, this);
        }
    }

    // Returns true when a complete value was assembled and written to Value.
    private bool TryAssembleTwoByteValue(int newValue, byte? controller)
    {
        var data = Math.Clamp(newValue, 0, 0x7F);

        bool isMsb;

        if (controller is not null && TryGetControllers(out var msbController, out var lsbController))
        {
            if (controller == msbController)
            {
                isMsb = true;
            }
            else if (controller == lsbController)
            {
                isMsb = false;
            }
            else
            {
                // Unrelated controller: leave any pending MSB untouched.
                return false;
            }
        }
        else
        {
            isMsb = !_waitingForSecondByte;
        }

        if (isMsb)
        {
            // A new MSB restarts the pair; nothing is published until the LSB arrives.
            _pendingMsb = data;
            _waitingForSecondByte = true;
            return false;
        }

        if (!_waitingForSecondByte)
        {
            // Orphan LSB with no matching MSB: drop it.
            return false;
        }

        _waitingForSecondByte = false;
        Value = Math.Clamp((_pendingMsb << 7) | data, MinValue, MaxValue);
        return true;
    }

    private bool TryGetControllers(out byte msbController, out byte lsbController)
    {
        msbController = 0;
        lsbController = 0;

        var codes = MidiCode.Split('|');

        return codes.Length == 2
            && byte.TryParse(codes[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out msbController)
            && byte.TryParse(codes[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out lsbController);
    }

    private void SendMidiValue(IAmpManager ampManager)
    {
        var codes = MidiCode.Split('|');

        switch (codes.Length)
        {
            case 1:
            {
                var messageId = MIDI.Command.ControlChange + codes[0];

                ampManager.SendMessage(messageId, messageId + Value.HexPair());
                break;
            }
            case 2:
            {
                var first = MIDI.Command.ControlChange + codes[0];
                var second = MIDI.Command.ControlChange + codes[1];

                var msb = (Value >> 7) & 0x7F;
                var lsb = Value & 0x7F;

                ampManager.SendMessage(first + "|" + codes[1], first + msb.HexPair() + "|" + second + lsb.HexPair());
                break;
            }
        }
    }

    private static float GetFloat(JsonElement json, string name)
    {
        if (!json.TryGetProperty(name, out var value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out var number) || value.ValueKind == JsonValueKind.String && float.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number))
        {
            return number;
        }

        return 0;
    }
}
