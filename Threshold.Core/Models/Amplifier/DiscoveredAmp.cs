using Threshold.Core.Models.Bluetooth;
namespace Threshold.Core.Models.Amplifier;

public sealed record DiscoveredAmp(string AmpType, DiscoveredBluetoothDevice Device);

