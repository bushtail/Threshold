using Threshold.Core.Models.Amplifier;
namespace Threshold.Core.Amplifier;

public sealed partial class Amp
{
    public async Task<AmpPreset> ReadActivePresetAsync(bool priority = false, CancellationToken cancellationToken = default)
    {
        var reply = await RequestActivePresetAsync(priority, cancellationToken);

        return AmpPresetCodec.Decode(reply, AmpType);
    }

    public async Task<AmpPreset> ReadIndexedPresetAsync(int presetIndex, CancellationToken cancellationToken = default)
    {
        var reply = await RequestIndexedPresetAsync(presetIndex, cancellationToken);

        return AmpPresetCodec.Decode(reply, AmpType);
    }

    public async Task<string> ReadPresetNameAsync(int presetIndex, CancellationToken cancellationToken = default)
    {
        var reply = await RequestPresetNameAsync(presetIndex, cancellationToken);

        return PresetNameCodec.DecodeOne(reply, presetIndex);
    }

    public async Task<IReadOnlyList<string>> ReadThreePresetNamesAsync(int startPresetIndex, CancellationToken cancellationToken = default)
    {
        var reply = await RequestThreePresetNamesAsync(startPresetIndex, cancellationToken);

        return PresetNameCodec.DecodeThree(reply, startPresetIndex);
    }

    public async Task<AmpPreset> SelectPresetAsync(int presetIndex, CancellationToken cancellationToken = default)
    {
        var reply = await SetActivePresetAsync(presetIndex, cancellationToken);

        return AmpPresetCodec.Decode(reply, AmpType);
    }

    public void RecallPreset(AmpPreset preset, int slotIndex)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidatePresetIndex(slotIndex);

        var packet = AmpPresetCodec.EncodeRecall(preset, slotIndex);
        var command = Convert.ToHexString(packet);

        _manager.SendMessage(command, command);
    }

    public async Task<bool> StorePresetAsync(AmpPreset preset, int slotIndex, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        ValidatePresetIndex(slotIndex);

        var packet = AmpPresetCodec.EncodeStore(preset, slotIndex);
        var command = Convert.ToHexString(packet);
        var responseKey = $"7204{slotIndex:X2}";
        var reply = await SendAndWaitAsync(command, command, responseKey, false, cancellationToken);

        return reply[8] == 0x04;
    }
}
