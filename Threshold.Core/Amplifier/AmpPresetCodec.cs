using System.Globalization;
using System.Text;
using Threshold.Core.Models.Amplifier;
namespace Threshold.Core.Amplifier;

public static class AmpPresetCodec
{
    private const int PacketLength = 75;
    private const int PresetIndexOffset = 9;
    private const int NameOffset = 10;
    private const int NameLength = 18;
    private const int ControlsOffset = 29;

    private static readonly byte[] WriteHeader = [0xF0, 0x00, 0x21, 0x15, 0x7F, 0x7F, 0x7F];
    private static readonly byte[] WriteTrailer = [0x03, 0x04, 0x01, 0x02, 0x03, 0x04, 0xF7];

    public static AmpPreset Decode(ReadOnlySpan<byte> reply, string ampType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ampType);

        if (reply.Length != PacketLength || !reply[..4].SequenceEqual(WriteHeader.AsSpan(0, 4)) || reply[7] is not (0x72 or 0x73) || reply[8] != 0x03 || reply[^1] != 0xF7)
        {
            throw new FormatException("Expected a complete Marshall preset reply.");
        }

        var name = Encoding.Latin1.GetString(reply.Slice(NameOffset, NameLength));
        var presetIndex = reply[PresetIndexOffset];

        return new AmpPreset(name, presetIndex, ampType)
        {
            Gain = reply[29],
            Bass = reply[30],
            Middle = reply[31],
            Treble = reply[32],
            Volume = reply[33],
            PedalState = reply[34] == 0x01,
            PedalType = ToHex(reply[35]),
            PedalParameter1 = reply[36],
            PedalParameter2 = reply[37],
            PedalParameter3 = reply[38],
            PedalParameter4 = reply[39],
            PreAmpState = reply[40] == 0x01,
            PreAmpType = ToHex(reply[41]),
            PreAmpThreshold = reply[42],
            ModulationState = reply[43] == 0x01,
            ModulationType = ToHex(reply[44]),
            ModulationParameter2 = reply[45],
            ModulationParameter3 = reply[46],
            ModulationParameter1 = reply[47],
            ModulationParameter4 = reply[48],
            DelayState = reply[49] == 0x01,
            DelayType = ToHex(reply[50]),
            DelayTime = (reply[51] << 7) + reply[52],
            DelayParameter2 = reply[53],
            DelayParameter3 = reply[54],
            DelayParameter4 = reply[55],
            ReverbState = reply[56] == 0x01,
            ReverbType = ToHex(reply[57]),
            ReverbParameter1 = reply[58],
            ReverbParameter2 = reply[59],
            ReverbParameter3 = reply[60],
            ReverbParameter4 = reply[61],
            PowerAmpState = reply[62] == 0x01,
            PowerAmpType = ToHex(reply[63]),
            CabinetState = reply[64] == 0x01,
            CabinetType = ToHex(reply[65]),
            PowerAmpParameter1 = reply[66],
            PowerAmpParameter2 = reply[67]
        };
    }

    public static byte[] EncodeRecall(AmpPreset preset, int slotIndex)
    {
        return Encode(preset, slotIndex, 0x73);
    }

    public static byte[] EncodeStore(AmpPreset preset, int slotIndex)
    {
        return Encode(preset, slotIndex, 0x72);
    }

    private static byte[] Encode(AmpPreset preset, int slotIndex, byte command)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentOutOfRangeException.ThrowIfNegative(slotIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slotIndex, 127);

        var packet = new byte[PacketLength];
        var name = PresetNameNormalizer.Normalize(preset.PresetName, NameLength).PadRight(NameLength);
        var delayTime = preset.DelayTime;

        WriteHeader.CopyTo(packet, 0);
        packet[7] = command;
        packet[8] = 0x02;
        packet[PresetIndexOffset] = (byte)slotIndex;
        Encoding.ASCII.GetBytes(name.AsSpan(), packet.AsSpan(NameOffset, NameLength));
        packet[28] = 0x00;

        ReadOnlySpan<byte> controls =
        [
            ToMIDIByte(preset.Gain),
            ToMIDIByte(preset.Bass),
            ToMIDIByte(preset.Middle),
            ToMIDIByte(preset.Treble),
            ToMIDIByte(preset.Volume),
            ToState(preset.PedalState),
            ParseType(preset.PedalType),
            ToMIDIByte(preset.PedalParameter1),
            ToMIDIByte(preset.PedalParameter2),
            ToMIDIByte(preset.PedalParameter3),
            ToMIDIByte(preset.PedalParameter4),
            ToState(preset.PreAmpState),
            ParseType(preset.PreAmpType),
            ToMIDIByte(preset.PreAmpThreshold),
            ToState(preset.ModulationState),
            ParseType(preset.ModulationType),
            ToMIDIByte(preset.ModulationParameter2),
            ToMIDIByte(preset.ModulationParameter3),
            ToMIDIByte(preset.ModulationParameter1),
            ToMIDIByte(preset.ModulationParameter4),
            ToState(preset.DelayState),
            ParseType(preset.DelayType),
            ToMIDIByte(delayTime >> 7),
            ToMIDIByte(delayTime & 0x7F),
            ToMIDIByte(preset.DelayParameter2),
            ToMIDIByte(preset.DelayParameter3),
            ToMIDIByte(preset.DelayParameter4),
            ToState(preset.ReverbState),
            ParseType(preset.ReverbType),
            ToMIDIByte(preset.ReverbParameter1),
            ToMIDIByte(preset.ReverbParameter2),
            ToMIDIByte(preset.ReverbParameter3),
            ToMIDIByte(preset.ReverbParameter4),
            ToState(preset.PowerAmpState),
            ParseType(preset.PowerAmpType),
            ToState(preset.CabinetState),
            ParseType(preset.CabinetType),
            ToMIDIByte(preset.PowerAmpParameter1),
            ToMIDIByte(preset.PowerAmpParameter2)
        ];

        controls.CopyTo(packet.AsSpan(ControlsOffset));
        WriteTrailer.CopyTo(packet, ControlsOffset + controls.Length);

        return packet;
    }

    private static byte ToState(bool enabled)
    {
        return enabled ? (byte)0x01 : (byte)0x00;
    }

    private static string ToHex(byte value)
    {
        return value.ToString("X2", CultureInfo.InvariantCulture);
    }

    private static byte ParseType(string value)
    {
        return !byte.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var result) ? throw new FormatException($"Invalid preset effect type '{value}'.") : ToMIDIByte(result);
    }

    private static byte ToMIDIByte(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 127);

        return (byte)value;
    }
}
