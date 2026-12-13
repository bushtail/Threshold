using System.Globalization;
namespace Threshold.Core.Utilities;

public static class HexExtensions
{
    public static string HexPair(this int value) => value.ToString("x2", CultureInfo.InvariantCulture);

    public static string ToHexStringLower(this ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

    public static byte[]? HexByteArray(this string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);

        if (hex.Length == 0)
        {
            return null;
        }

        return hex.Length % 2 != 0 ? throw new FormatException("Hex text must contain pairs of characters.") : Convert.FromHexString(hex);
    }

    public static bool TryParseHex(string? hex, out byte[] bytes)
    {
        bytes = [];

        if (string.IsNullOrEmpty(hex) || hex.Length % 2 != 0)
        {
            return false;
        }

        try
        {
            bytes = Convert.FromHexString(hex);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static int HexInt(this string hex) => int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    public static string UUID128(this string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value.Length switch
        {
            4 => $"0000{value}-0000-1000-8000-00805F9B34FB",
            8 => $"{value}-0000-1000-8000-00805F9B34FB",
            _ => value
        };
    }
}