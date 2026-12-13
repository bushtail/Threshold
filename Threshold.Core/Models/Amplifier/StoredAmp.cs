namespace Threshold.Core.Models.Amplifier;

public sealed record StoredAmp(string SerialNumber, string AmpType, string DeviceIdentifier, string? ModelName, string? ImageName, DateTimeOffset? LastFirmwareCheck);

