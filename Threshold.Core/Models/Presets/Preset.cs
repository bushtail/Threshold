using System.Globalization;
using System.Text.Json;
using Threshold.Core.Extensions;
namespace Threshold.Core.Models.Presets;

public sealed class Preset
{
    public string PresetName { get; set; } = "";
    public string? PresetDescription { get; set; }
    public string AmpType { get; set; } = "Unknown";
    public EPresetSource Source { get; set; } = EPresetSource.Default;

    public string? ClientPresetId { get; set; }
    public int PresetVersion { get; set; } = 2;
    public int? PresetIndex { get; set; }
    public string? ControlData { get; set; }

    public string? ArtistId { get; set; }
    public string? ArtistName { get; set; }
    public string? ArtistImageUrl { get; set; }
    public string? TrackId { get; set; }
    public string? TrackName { get; set; }
    public string? TrackImageUrl { get; set; }
    public string? PresetImageUrl { get; set; }
    public string? PresetImageFileName { get; set; }
    public string? YouTubeUrl { get; set; }
    public string? SoundCloudUrl { get; set; }

    public DateTimeOffset? LastModified { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsLoaded { get; set; } = true;

    public Preset() { }

    public Preset(string presetName)
    {
        PresetName = presetName.TrimEnd();
    }

    public Preset(string presetName, int presetIndex, EPresetSource source, string ampType = "Unknown")
    {
        PresetName = presetName.TrimEnd();
        PresetIndex = presetIndex;
        Source = source;
        AmpType = ampType;
    }

    public string? PresetIndexToString() => PresetIndex is { } index ? index < 10 ? $"0{index}" : index.ToString() : null;

    public bool Matches(Preset? other)
    {
        if (other is null)
        {
            return false;
        }

        return Source switch
        {
            EPresetSource.Default => other.Source == EPresetSource.Default,

            EPresetSource.Amp => other.Source == EPresetSource.Amp && PresetIndex == other.PresetIndex,

            EPresetSource.UserLibrary => other.Source == EPresetSource.UserLibrary && ClientPresetId is not null && ClientPresetId == other.ClientPresetId,

            _ => false
        };
    }

    public static Preset FromJson(JsonElement json)
    {
        var preset = new Preset
        {
            PresetName = (json.OptStringNullable("name", "") ?? "").TrimEnd(),
            PresetDescription = json.OptStringNullable("description"),
            ClientPresetId = json.OptStringNullable("clientPresetId")?.ToUpperInvariant(),
            PresetVersion = json.OptIntNullable("presetVersion", 2) ?? 2,
            ArtistId = json.OptStringNullable("artistId"),
            ArtistName = json.OptStringNullable("artistName"),
            ArtistImageUrl = json.OptStringNullable("artistImageUrl"),
            TrackId = json.OptStringNullable("trackId"),
            TrackName = json.OptStringNullable("trackName"),
            TrackImageUrl = json.OptStringNullable("trackImageUrl"),
            PresetImageUrl = json.OptStringNullable("coverImageUrl"),
            YouTubeUrl = json.OptStringNullable("youTubeUrl"),
            SoundCloudUrl = json.OptStringNullable("soundCloudUrl"),
            LastModified = ParseDate(json.OptStringNullable("lastModifiedDate"))
        };

        if (!json.TryGetProperty("controlData", out var controlData) || controlData.ValueKind != JsonValueKind.Array)
        {
            return preset;
        }

        foreach (var entry in controlData.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var ampType = entry.OptStringNullable("ampType");

            var data = entry.OptStringNullable("controlData");

            if (!string.IsNullOrEmpty(ampType))
            {
                preset.AmpType = ampType;
            }

            if (!string.IsNullOrEmpty(data))
            {
                preset.ControlData = data;
            }
        }

        return preset;
    }

    private static DateTimeOffset? ParseDate(string? text) => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
