using System.Globalization;
using System.Text.Json;
using Threshold.Core.Extensions;
namespace Threshold.Core.Models.Amplifier;

public sealed record SupportedAmp(string AmpType, string AdvertisedServiceUuid, IReadOnlyList<string> AmpManufacturerIds, bool IsDefault, DateTimeOffset? LastUpdated)
{
    public static SupportedAmp FromJson(JsonElement json)
    {
        var dateText = json.OptStringNullable("lastUpdated");

        DateTimeOffset? lastUpdated = DateTimeOffset.TryParse(dateText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate) ? parsedDate : null;

        return new SupportedAmp(
            AmpType: json.OptStringNullable("ampType", "unknown") ?? "unknown",
            AdvertisedServiceUuid: json.OptStringNullable("advertisedServiceUUID", "unknown") ?? "unknown",
            AmpManufacturerIds: (json.OptStringNullable("ampManufacturerID", "unknown") ?? "unknown").Split('|'),
            IsDefault: json.OptBooleanNullable("isDefault", false) ?? false,
            LastUpdated: lastUpdated
        );
    }
}