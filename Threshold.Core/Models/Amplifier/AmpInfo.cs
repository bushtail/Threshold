namespace Threshold.Core.Models.Amplifier;

public sealed class AmpInfo
{
    public string? SerialNumber { get; set; }
    public VersionModel? HardwareVersion { get; set; }
    public VersionModel? BootloaderVersion { get; set; }
    public VersionModel? McuVersion { get; set; }
    public VersionModel? DspVersion { get; set; }
    public VersionModel? BluetoothVersion { get; set; }
}