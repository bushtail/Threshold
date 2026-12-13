using System.Text.Json;
namespace Threshold.Core.Models.Amplifier;

public sealed record AmpService(Guid ServiceUuid, Guid? WriteWithResponseUuid, Guid WriteWithoutResponseUuid, Guid NotifyUuid)
{
    public static AmpService FromJson(JsonElement json)
    {
        var serviceUuid = Guid.Parse(json.GetProperty("serviceUUID").GetString()!);

        var writeWithoutResponseUuid = Guid.Parse(json.GetProperty("writeWithoutResponseUUID").GetString()!);

        var notifyUuid = Guid.Parse(json.GetProperty("notifyUUID").GetString()!);

        Guid? writeWithResponseUuid = null;

        if (json.TryGetProperty("writeWithResponseUUID", out var value) && value.ValueKind == JsonValueKind.String)
        {
            writeWithResponseUuid = Guid.Parse(value.GetString()!);
        }

        return new AmpService(serviceUuid, writeWithResponseUuid, writeWithoutResponseUuid, notifyUuid);
    }
}
