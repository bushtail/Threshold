namespace Threshold.Core.Models.Amplifier;

public sealed record StoredPreset(string PresetID, string AmpType, string Name, string? Description, string ControlData, string? ImageFileName, DateTimeOffset LastModified);

