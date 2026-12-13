using System.Globalization;
using System.Text.Json;
namespace Threshold.Core.Extensions;

public static class JsonExtensions
{
    public static string? OptStringNullable(this JsonElement obj, string name, string? fallback = null)
    {
        return TryGetValue(obj, name, out var value) ? AsString(value) : fallback;
    }

    public static string? OptStringNullable(this JsonElement array, int index, string? fallback = null)
    {
        if (array.ValueKind != JsonValueKind.Array || index < 0 || index >= array.GetArrayLength()) return fallback;

        var value = array[index];
        return value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? fallback : AsString(value);
    }

    public static bool? OptBooleanNullable(this JsonElement obj, string name, bool? fallback = null)
    {
        if (!TryGetValue(obj, name, out var value))
        {
            return fallback;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(value.GetString(), out var result) => result,
            _ => fallback ?? false
        };
    }

    public static int? OptIntNullable(this JsonElement obj, string name, int? fallback = null)
    {
        if (!TryGetValue(obj, name, out var value))
        {
            return fallback;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) || value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
        {
            return number;
        }

        return fallback ?? 0;
    }

    public static long? OptLongNullable(this JsonElement obj, string name, long? fallback = null)
    {
        if (!TryGetValue(obj, name, out var value))
        {
            return fallback;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) || value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
        {
            return number;
        }

        return fallback ?? 0L;
    }

    private static bool TryGetValue(JsonElement obj, string name, out JsonElement value)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out value) && value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined)
        {
            return true;
        }

        value = default;
        return false;
    }

    private static string AsString(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.GetRawText();
}