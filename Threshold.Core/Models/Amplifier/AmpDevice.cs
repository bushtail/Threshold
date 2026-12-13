using Threshold.Core.Abstractions;
using Threshold.Core.Events;
using Threshold.Core.Protocol;
namespace Threshold.Core.Models.Amplifier;

public sealed class AmpDevice
{
    public string AmpType { get; }
    public EAmpDeviceType DeviceType { get; }
    public string DeviceIdMidiCode { get; }
    public string? StateMidiCode { get; }

    public string DeviceName { get; init; } = "";
    public string DeviceShortName { get; init; } = "";
    public string DeviceInfo { get; init; } = "";
    public string? DeviceImage { get; init; }
    public string SelectTypeMidiCode { get; init; } = "unknown";
    public int DeviceIndex { get; init; } = 1;

    public List<AmpParameter> Parameters { get; } = [];

    public bool IsOn { get; private set; }
    public bool OriginalIsOn { get; set; }

    public AmpDevice(string ampType, EAmpDeviceType deviceType, string deviceIdMidiCode, string? stateMidiCode)
    {
        AmpType = ampType;
        DeviceType = deviceType;
        DeviceIdMidiCode = deviceIdMidiCode;
        StateMidiCode = stateMidiCode;

        IsOn = stateMidiCode is null;
        OriginalIsOn = IsOn;
    }

    public void SetIsOn(bool isOn, EValueSource source, IAmpManager ampManager, IEventBus eventBus, bool isOriginalValue = false)
    {
        if (StateMidiCode is null)
        {
            return;
        }

        IsOn = isOn;

        if (isOriginalValue)
        {
            OriginalIsOn = isOn;
        }

        switch (source)
        {
            case EValueSource.App:
            {
                var hexValue = MIDI.Command.ControlChange + StateMidiCode + (isOn ? MIDI.State.On : MIDI.State.Off);

                ampManager.SendMessage(StateMidiCode, hexValue);
                break;
            }
            case EValueSource.Bluetooth:
            {
                eventBus.SendEvent(GatewayEvents.AmpDeviceStateChanged, this, this);
                break;
            }
        }

        if (source != EValueSource.Ignore)
        {
            eventBus.SendEvent(GatewayEvents.ControlChanged, this, this);
        }
    }
}