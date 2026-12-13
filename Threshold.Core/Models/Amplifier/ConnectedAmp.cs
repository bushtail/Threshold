using Threshold.Core.Amplifier;
namespace Threshold.Core.Models.Amplifier;

public sealed record ConnectedAmp(Amp Amp, AmpDeviceInfo Info, AmpConfigModel? Model);

