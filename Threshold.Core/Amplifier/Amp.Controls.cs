using System.Globalization;
using Threshold.Core.Models.Amplifier;
using Threshold.Core.Protocol;
namespace Threshold.Core.Amplifier;

public sealed partial class Amp
{
    private readonly MIDIMessageReader _MIDIReader = new();
    private readonly object _controlsGate = new();
    private readonly Dictionary<byte, byte> _controlValues = new();

    public int? ActiveSlotIndex { get; private set; }

    public bool? IsTunerEnabled { get; private set; }

    public event Action<byte, byte>? ControlChanged;

    public event Action<int>? ActiveSlotChanged;

    public event Action<AmpTunerData>? TunerDataReceived;

    public event Action<bool>? TunerModeChanged;

    public void SetControlValue(string MIDICode, int value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var codes = MIDICode.Split('|');

        if (codes.Length == 1)
        {
            SendControlChange(ParseMIDIByte(codes[0]), value);
            return;
        }

        if (codes.Length != 2)
        {
            throw new FormatException("Expected one MIDI controller code or an MSB|LSB pair.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 0x3FFF);

        var MSBController = ParseMIDIByte(codes[0]);
        var LSBController = ParseMIDIByte(codes[1]);

        SendControlChange(MSBController, value >> 7, withResponse: false);
        SendControlChange(LSBController, value & 0x7F);
    }

    public void SetEffectEnabled(AmpDevice device, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(device);

        if (string.IsNullOrEmpty(device.StateMidiCode))
        {
            throw new InvalidOperationException("This effect has no MIDI on/off control.");
        }

        SetControlValue(device.StateMidiCode, enabled ? 1 : 0);
    }

    public void SelectEffect(AmpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        SetControlValue(device.SelectTypeMidiCode, ParseMIDIByte(device.DeviceIdMidiCode));
    }

    // Returns the last value reported by the amp for this controller.
    public int? GetReportedControlValue(string MIDICode)
    {
        var codes = MIDICode.Split('|');

        if (codes.Length is < 1 or > 2)
        {
            throw new FormatException("Expected one MIDI controller code or an MSB|LSB pair.");
        }

        var firstController = ParseMIDIByte(codes[0]);
        var secondController = codes.Length == 2 ? ParseMIDIByte(codes[1]) : (byte?)null;

        lock (_controlsGate)
        {
            if (!_controlValues.TryGetValue(firstController, out var firstValue))
            {
                return null;
            }

            if (secondController is null)
            {
                return firstValue;
            }

            if (!_controlValues.TryGetValue(secondController.Value, out var secondValue))
            {
                return null;
            }

            return (firstValue << 7) | secondValue;
        }
    }

    private void ApplyControls(ReadOnlySpan<byte> message)
    {
        if (message.Length == 3 && message[0] == 0xA0)
        {
            TunerDataReceived?.Invoke(new AmpTunerData(message[1], message[2]));
            return;
        }

        if (message.Length == 3 && message[0] == 0xB0)
        {
            var controller = message[1];
            var value = message[2];

            if (controller == 0x34)
            {
                if (value is 0x00 or 0x01)
                {
                    IsTunerEnabled = value == 0x01;
                    TunerModeChanged?.Invoke(value == 0x01);
                }

                return;
            }

            lock (_controlsGate)
            {
                _controlValues[controller] = value;
            }

            ControlChanged?.Invoke(controller, value);
            return;
        }

        if (message.Length == 2 && message[0] == 0xC0)
        {
            SetReportedActiveSlot(message[1]);
            return;
        }

        if (message.Length == 75 && message[0] == 0xF0 && message[1] == 0x00 && message[2] == 0x21 && message[3] == 0x15 && message[7] == 0x73 && message[8] == 0x03)
        {
            SetReportedActiveSlot(message[9]);
        }
    }

    private void SetReportedActiveSlot(int slotIndex)
    {
        if (slotIndex >= AvailablePresets || ActiveSlotIndex == slotIndex)
        {
            return;
        }

        ActiveSlotIndex = slotIndex;
        ActiveSlotChanged?.Invoke(slotIndex);
    }

    private void SendControlChange(byte controller, int value, bool withResponse = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 0x7F);

        var commandID = $"B0{controller:X2}";
        var command = $"{commandID}{value:X2}";

        _manager.SendMessage(commandID, command, withResponse: withResponse);
    }

    private static byte ParseMIDIByte(string code)
    {
        if (!byte.TryParse(code, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var result) || result > 0x7F)
        {
            throw new FormatException($"Invalid MIDI data byte '{code}'.");
        }

        return result;
    }

    private void ResetControlsOnDisconnect(EAmpConnectionState state)
    {
        if (state != EAmpConnectionState.Disconnected)
        {
            return;
        }

        lock (_controlsGate)
        {
            _MIDIReader.Reset();
            _controlValues.Clear();
        }

        ActiveSlotIndex = null;
        IsTunerEnabled = null;

        FailPendingRequests(new IOException("The amp disconnected before replying."));
    }
}
