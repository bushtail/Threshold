using System.Text.Json;
using Threshold.Core.Extensions;

namespace Threshold.Core.Models.Amplifier;

public sealed record AmpConfigModel(string ModelName, int FamilyId, int ModelId, int DeviceId, string? AmpImage)
{
    public static AmpConfigModel FromJson(JsonElement json) => new(
        ModelName: json.OptStringNullable("ampName", "") ?? "", 
        FamilyId: json.OptIntNullable("familyId", 0) ?? 0, 
        ModelId: json.OptIntNullable("modelId", 0) ?? 0, 
        DeviceId: json.OptIntNullable("deviceId", 0) ?? 0, 
        AmpImage: json.OptStringNullable("ampImage", "")
    );
}