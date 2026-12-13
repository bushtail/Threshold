namespace Threshold.Core.Models.Amplifier;

public sealed record AmpDeviceInfo(int FamilyId, int ModelId, int DeviceId, string SerialNumber, VersionModel HardwareVersion, VersionModel BootloaderVersion)
{
    public VersionModel? MCUVersion { get; init; }

    public VersionModel? DSPVersion { get; init; }

    // When this is null, the amp can be queried using RequestBluetoothVersion().
    public VersionModel? BluetoothVersion { get; init; }
}
