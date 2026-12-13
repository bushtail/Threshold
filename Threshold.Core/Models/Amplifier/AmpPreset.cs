using Threshold.Core.Protocol;
namespace Threshold.Core.Models.Amplifier;

public sealed class AmpPreset
{
    public string PresetName { get; set; } = "";
    public int PresetIndex { get; set; }
    public string AmpType { get; set; } = "";

    public int Gain { get; set; }
    public int Bass { get; set; }
    public int Middle { get; set; }
    public int Treble { get; set; }
    public int Volume { get; set; }

    public bool PedalState { get; set; }
    public string PedalType { get; set; } = MIDI.State.Off;
    public int PedalParameter1 { get; set; }
    public int PedalParameter2 { get; set; }
    public int PedalParameter3 { get; set; }
    public int PedalParameter4 { get; set; }

    public bool PreAmpState { get; set; }
    public string PreAmpType { get; set; } = MIDI.State.Off;
    public int PreAmpThreshold { get; set; }

    public bool ModulationState { get; set; }
    public string ModulationType { get; set; } = MIDI.State.Off;
    public int ModulationParameter1 { get; set; }
    public int ModulationParameter2 { get; set; }
    public int ModulationParameter3 { get; set; }
    public int ModulationParameter4 { get; set; }

    public bool DelayState { get; set; }
    public string DelayType { get; set; } = MIDI.State.Off;
    public int DelayTime { get; set; }
    public int DelayParameter2 { get; set; }
    public int DelayParameter3 { get; set; }
    public int DelayParameter4 { get; set; }

    public bool ReverbState { get; set; }
    public string ReverbType { get; set; } = MIDI.State.Off;
    public int ReverbParameter1 { get; set; }
    public int ReverbParameter2 { get; set; }
    public int ReverbParameter3 { get; set; }
    public int ReverbParameter4 { get; set; }

    public bool PowerAmpState { get; set; }
    public string PowerAmpType { get; set; } = MIDI.State.Off;
    public int PowerAmpParameter1 { get; set; }
    public int PowerAmpParameter2 { get; set; }

    public bool CabinetState { get; set; }
    public string CabinetType { get; set; } = MIDI.State.Off;

    public AmpPreset() { }

    public AmpPreset(string presetName, int presetIndex, string ampType)
    {
        PresetName = presetName;
        PresetIndex = presetIndex;
        AmpType = ampType;
    }

    public static string PresetIndexToString(int presetIndex) => presetIndex < 10 ? $"0{presetIndex}" : presetIndex.ToString();

    public string PresetIndexToString() => PresetIndexToString(PresetIndex);

    public int DelayTimeMSB => DelayTime >> 7 & 0x7F;
    public int DelayTimeLSB => DelayTime & 0x7F;

    public void SetDelayTime(int msb, int lsb) => DelayTime = (msb << 7) + lsb;
}
