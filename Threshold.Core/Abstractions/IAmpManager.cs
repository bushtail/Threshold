using Threshold.Core.Amplifier;
using Threshold.Core.Models.Amplifier;

namespace Threshold.Core.Abstractions;

public interface IAmpManager
{
    Amp? CurrentAmp { get; }
    BTAmp? ConnectedAmp { get; }
    IReadOnlyList<BTAmp> DiscoveredAmps { get; }
    
    bool IsConnected { get; }
    bool IsConnecting { get; }
    
    Task ScanForAmpsAsync(CancellationToken cancellationToken = default);
    
    Task<bool> ConnectAsync(BTAmp amp, CancellationToken cancellationToken = default);
    Task<bool> AutoConnectAsync(CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);
    bool SendMessage(string messageId, string hexValue, bool priority = false);
}
