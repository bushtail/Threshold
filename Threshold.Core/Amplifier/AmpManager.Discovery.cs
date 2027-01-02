using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using InTheHand.Bluetooth;
using Threshold.Core.Models.Amplifier;
using Threshold.Core.Models.Bluetooth;
using BluetoothAPI = InTheHand.Bluetooth.Bluetooth;

namespace Threshold.Core.Amplifier;

public sealed partial class AmpManager
{
    public async Task<IReadOnlyList<DiscoveredAmp>> ScanAmpsAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var supportedAmps = await _configurationProvider.GetSupportedAmpsAsync(cancellationToken);
        var configsByUUID = new Dictionary<Guid, List<SupportedAmp>>();

        foreach (var supported in supportedAmps)
        {
            if (!TryParseServiceUUID(supported.AdvertisedServiceUuid, out var serviceUUID))
            {
                continue;
            }

            JsonElement? config;

            try
            {
                config = await _configurationProvider.GetRawConfigAsync(supported.AmpType, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One bad local config should not hide the other amp types.
                Debug.WriteLine($"Skipping amp type {supported.AmpType} because its configuration could not be loaded: {exception.Message}");
                continue;
            }

            if (config is null)
            {
                continue;
            }

            if (!configsByUUID.TryGetValue(serviceUUID, out var candidates))
            {
                candidates = new List<SupportedAmp>();
                configsByUUID.Add(serviceUUID, candidates);
            }

            candidates.Add(supported);
        }

        var discovered = new Dictionary<string, DiscoveredAmp>(StringComparer.Ordinal);

        foreach (var (serviceUUID, candidates) in configsByUUID)
        {
            // Separate scans preserve the service UUID used to match each result.
            var filter = new BluetoothLEScanFilter();
            filter.Services.Add(serviceUUID);

            var options = new RequestDeviceOptions();
            options.Filters.Add(filter);

            var devices = (await BluetoothAPI.ScanForDevicesAsync(options, cancellationToken)).ToArray();

            try
            {
                foreach (var device in devices)
                {
                    var name = device.Name ?? string.Empty;
                    var match = candidates.FirstOrDefault(candidate => MatchesAdvertisedName(candidate, name));

                    if (match is null)
                    {
                        continue;
                    }

                    var peripheral = new DiscoveredBluetoothDevice(device.Id, name, EBluetoothConnectionType.BLE);

                    discovered.TryAdd(peripheral.Identifier, new DiscoveredAmp(match.AmpType, peripheral));
                }
            }
            finally
            {
                // Dispose every scanned device, including the ones after a failure.
                foreach (var device in devices)
                {
                    device.Dispose();
                }
            }
        }

        return discovered.Values.ToArray();
    }

    // Dispose the returned Amp when you finish using its command API.
    public async Task<ConnectedAmp> ConnectAmpAsync(DiscoveredAmp target, int? requestedMTU = null, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(target);

        var config = await _configurationProvider.GetRawConfigAsync(target.AmpType, cancellationToken);

        if (config is null)
        {
            throw new InvalidOperationException($"No configuration exists for amp type {target.AmpType}.");
        }

        var availablePresets = config.Value.GetProperty("availablePresets").GetInt32();

        switch (target.Device.ConnectionType)
        {
            case EBluetoothConnectionType.BLE:
                await ConnectBLEAsync(target.AmpType, target.Device.Identifier, requestedMTU, cancellationToken);
                break;
            case EBluetoothConnectionType.Classic:
                await ConnectClassicAsync(target.AmpType, target.Device.Identifier, cancellationToken);
                break;
            default:
                throw new NotSupportedException($"Unsupported connection type {target.Device.ConnectionType}.");
        }

        var amp = new Amp(this, target.AmpType, availablePresets);

        try
        {
            var reply = await WaitForInfoReplyAsync(amp, 0x11, () => amp.RequestDeviceInfo(priority: true), cancellationToken);
            var info = AmpInfoCodec.DecodeDeviceInfo(reply);
            var model = await _configurationProvider.GetAmpModelAsync(info.FamilyId, info.ModelId, info.DeviceId, cancellationToken);

            if (info.BluetoothVersion is null)
            {
                try
                {
                    var versionReply = await WaitForInfoReplyAsync(amp, 0x62, amp.RequestBluetoothVersion, cancellationToken);
                    var version = AmpInfoCodec.DecodeBluetoothVersion(versionReply);

                    info = info with { BluetoothVersion = version };
                }
                catch (TimeoutException)
                {
                    // Some amps never answer the separate Bluetooth version request.
                }
                catch (FormatException)
                {
                    // The version is optional, so a malformed version reply must not fail the connect.
                }
            }

            return new ConnectedAmp(amp, info, model);
        }
        catch
        {
            amp.Dispose();

            try
            {
                await DisconnectAsync();
            }
            catch (Exception cleanupException)
            {
                // Keep the original connect failure as the exception the caller sees.
                Debug.WriteLine($"Disconnect after a failed amp connect also failed: {cleanupException.Message}");
            }

            throw;
        }
    }

    private async Task<byte[]> WaitForInfoReplyAsync(Amp amp, byte command, Action sendRequest, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var completion = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);

        amp.RawMessageReceived += OnReply;
        StateChanged += OnStateChanged;

        try
        {
            sendRequest();

            return await completion.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        }
        finally
        {
            amp.RawMessageReceived -= OnReply;
            StateChanged -= OnStateChanged;
        }

        void OnReply(byte[] message)
        {
            if (message.Length < 10 || message[0] != 0xF0 || message[1] != 0x00 || message[2] != 0x21 || message[3] != 0x15 || message[7] != command || message[^1] != 0xF7)
            {
                return;
            }

            if (command == 0x62 && (message[8] != 0x03 || message[9] != 0x04))
            {
                return;
            }

            completion.TrySetResult(message);
        }

        void OnStateChanged(EAmpConnectionState state)
        {
            if (state == EAmpConnectionState.Disconnected)
            {
                completion.TrySetException(new IOException("The amp disconnected before replying."));
            }
        }
    }

    private static bool MatchesAdvertisedName(SupportedAmp amp, string name)
    {
        return amp.AmpType == "CODE_LTE" ||
#if DEBUG
            name == "BTTestRig" ||
#endif
            amp.AmpManufacturerIds.Any(id => id.Length > 0 && name.Contains(id, StringComparison.Ordinal));
    }

    private static bool TryParseServiceUUID(string? value, out Guid UUID)
    {
        if (Guid.TryParse(value, out UUID))
        {
            return true;
        }

        if (value is not { Length: 4 or 8 } || !uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var shortUUID))
        {
            return false;
        }

        UUID = Guid.Parse($"{shortUUID:X8}-0000-1000-8000-00805F9B34FB");

        return true;
    }
}
