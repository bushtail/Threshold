namespace Threshold.Core.Models.Amplifier;

public sealed class BTAmp : IEquatable<BTAmp>
{
    public string AmpType { get; }
    public string SerialNumber { get; private set; }

    public string? AmpModel { get; set; }
    public string? AmpImage { get; set; }
    public DateTimeOffset? LastFirmwareCheck { get; set; }

    public string? MacAddress { get; private set; }

    public string? DeviceId { get; private set; }

    public BTAmp(string ampType = "", string serialNumber = "", string? macAddress = null, string? ampModel = null)
    {
        AmpType = ampType;
        SerialNumber = serialNumber;
        MacAddress = macAddress;
        AmpModel = ampModel;
    }

    public void UpdateDiscoveredDevice(string deviceId, string? deviceName, string? macAddress = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);

        DeviceId = deviceId;
        MacAddress = macAddress;

        var serialNumber = GetSerialNumber(deviceName);
        SerialNumber = serialNumber ?? "";
    }

    public string FormattedName()
    {
        var name = string.IsNullOrEmpty(AmpModel) ? "CODE" : AmpModel;

        return SerialNumber.Length == 0 ? name : $"{name} - {SerialNumber}";
    }

    public static string? GetSerialNumber(string? deviceName)
    {
        if (string.IsNullOrEmpty(deviceName))
        {
            return null;
        }

        var parts = deviceName.Split(' ');
        return parts.Length >= 2 ? parts[1] : null;
    }

    public bool Equals(BTAmp? other) => other is not null && AmpType == other.AmpType && SerialNumber == other.SerialNumber;

    public override bool Equals(object? obj) => obj is BTAmp other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(AmpType, SerialNumber);
}
