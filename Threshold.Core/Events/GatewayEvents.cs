namespace Threshold.Core.Events;

public static class GatewayEvents
{
    public const string ActivePresetChanged = "onActivePresetChanged";
    public const string AmpConnectResult = "onAmpConnectResult";
    public const string AmpConnected = "onAmpConnected";
    public const string AmpConnectionStatusUpdate = "onAmpConnectionStatusUpdate";
    public const string AmpDeviceChanged = "onAmpDeviceTypeChanged";
    public const string AmpDeviceStateChanged = "onAmpDeviceStateChanged";
    public const string AmpDisconnected = "onAmpDisconnected";
    public const string AmpDiscovered = "onAmpDiscovered";
    public const string AmpEnteredTunerMode = "onAmpEnteredTunerMode";
    public const string AmpExitedTunerMode = "onAmpExitedTunerMode";
    public const string AmpInfoUpdate = "onAmpInfoUpdate";
    public const string AmpPresetsLoadingStarted = "onAmpPresetsLoadingStarted";
    public const string AmpPresetsLoadingEnded = "onAmpPresetsLoadingEnded";
    public const string AmpScanningStarted = "onAmpScanningStarted";
    public const string AmpScanningEnded = "onAmpScanningEnded";
    public const string AmpTunerDataReceived = "onAmpTunerDataReceived";
    public const string ControlChanged = "onControlChanged";
    public const string NewFirmwareAvailable = "onNewFirmwareAvailable";
    public const string PresetsListChanged = "onPresetsListChanged";
}