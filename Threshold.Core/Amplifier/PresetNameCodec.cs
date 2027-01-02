using System.Text;
namespace Threshold.Core.Amplifier;

public static class PresetNameCodec
{
    private const int NameOffset = 10;
    private const int NameLength = 18;

    public static string DecodeOne(ReadOnlySpan<byte> reply, int presetIndex)
    {
        ValidateReply(reply, 0x07, presetIndex);

        return DecodeAt(reply, NameOffset);
    }

    public static IReadOnlyList<string> DecodeThree(ReadOnlySpan<byte> reply, int startPresetIndex)
    {
        ValidateReply(reply, 0x08, startPresetIndex);

        var names = new string[3];

        for (var index = 0; index < names.Length; index++)
        {
            names[index] = DecodeAt(reply, NameOffset + index * NameLength);
        }

        return names;
    }

    // Byte 7 is the 0x72 opcode, byte 8 the preset-name sub-opcode, and byte 9 the requested slot index.
    private static void ValidateReply(ReadOnlySpan<byte> reply, byte subOpcode, int presetIndex)
    {
        if (reply.Length < NameOffset || reply[7] != 0x72 || reply[8] != subOpcode || reply[9] != presetIndex)
        {
            throw new FormatException("The preset-name reply is incomplete or does not match the requested slot.");
        }
    }

    private static string DecodeAt(ReadOnlySpan<byte> reply, int offset)
    {
        if (reply.Length < offset + NameLength)
        {
            throw new FormatException("The preset-name reply is incomplete.");
        }

        var name = new StringBuilder(NameLength);

        for (var index = 0; index < NameLength; index++)
        {
            name.Append((char)reply[offset + index]);
        }

        return name.ToString();
    }
}
