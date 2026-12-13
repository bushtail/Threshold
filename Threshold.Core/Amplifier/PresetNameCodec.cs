using System.Text;
namespace Threshold.Core.Amplifier;

public static class PresetNameCodec
{
    private const int NameOffset = 10;
    private const int NameLength = 18;

    public static string DecodeOne(ReadOnlySpan<byte> reply)
    {
        return DecodeAt(reply, NameOffset);
    }

    public static IReadOnlyList<string> DecodeThree(ReadOnlySpan<byte> reply)
    {
        var names = new string[3];

        for (var index = 0; index < names.Length; index++)
        {
            names[index] = DecodeAt(reply, NameOffset + index * NameLength);
        }

        return names;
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
