using System.Diagnostics;
using Threshold.Core.Models.Bluetooth;
namespace Threshold.Core.Amplifier;

public sealed partial class Amp : IDisposable
{
    private readonly AmpManager _manager;
    private readonly ResponseListenerRegistry _listeners = new();

    private bool _disposed;

    public string AmpType { get; }

    public int AvailablePresets { get; }

    public event Action<byte[]>? RawMessageReceived;

    public Amp(AmpManager manager, string ampType, int availablePresets)
    {
        _manager = manager;
        AmpType = ampType;
        AvailablePresets = availablePresets;

        _manager.DataReceived += OnDataReceived;
        _manager.StateChanged += ResetControlsOnDisconnect;
    }

    public Task<byte[]> RequestActivePresetAsync(bool priority = false, CancellationToken cancellationToken = default)
    {
        return SendAndWaitAsync("F00021157F7F7F730100F7", "F00021157F7F7F730100F7", "730300", priority, cancellationToken);
    }

    public Task<byte[]> RequestIndexedPresetAsync(int presetIndex, CancellationToken cancellationToken = default)
    {
        ValidatePresetIndex(presetIndex);

        var index = presetIndex.ToString("X2");
        var command = $"F00021157F7F7F7201{index}F7";
        var responseKey = $"7203{index}";

        return SendAndWaitAsync(command, command, responseKey, false, cancellationToken);
    }

    public Task<byte[]> RequestPresetNameAsync(int presetIndex, CancellationToken cancellationToken = default)
    {
        ValidatePresetIndex(presetIndex);

        var command = $"F00021157F7F7F7207{presetIndex:X2}F7";
        var responseKey = $"7207{presetIndex:X2}";

        return SendAndWaitAsync(command, command, responseKey, false, cancellationToken);
    }

    public Task<byte[]> RequestThreePresetNamesAsync(int startPresetIndex, CancellationToken cancellationToken = default)
    {
        ValidatePresetIndex(startPresetIndex);

        var command = $"F00021157F7F7F7208{startPresetIndex:X2}F7";
        var responseKey = $"7208{startPresetIndex:X2}";

        return SendAndWaitAsync(command, command, responseKey, false, cancellationToken);
    }

    public Task<byte[]> SetActivePresetAsync(int presetIndex, CancellationToken cancellationToken = default)
    {
        ValidatePresetIndex(presetIndex);

        var command = $"C0{presetIndex:X2}";

        return SendAndWaitAsync(command, command, "730300", true, cancellationToken);
    }

    public void RequestDeviceInfo(bool priority = false)
    {
        const string command = "F00021157F7F7F10F7";

        _manager.SendMessage(command, command, priority);
    }

    public void RequestBluetoothVersion()
    {
        const string command = "F00021157F7F7F620104F7";

        _manager.SendMessage(command, command);
    }

    public void SetTunerMode(bool enabled)
    {
        var command = enabled ? "B03401" : "B03400";

        _manager.SendMessage(command, command);
    }

    private async Task<byte[]> SendAndWaitAsync(string commandID, string command, string responseKey, bool priority, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var completion = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var listener = new ResponseListener(
            completion,
            response => completion.TrySetResult((byte[])response!),
            exception => completion.TrySetException(exception));

        _listeners.AddListener(responseKey, listener);

        try
        {
            // Dispose sets _disposed before faulting pending listeners, so a listener added after that must fail here.
            ObjectDisposedException.ThrowIf(_disposed, this);

            _manager.SendMessage(commandID, command, priority);

            return await completion.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        }
        finally
        {
            _listeners.RemoveListener(completion);
        }
    }

    private void OnDataReceived(BTReceivedData received)
    {
        IReadOnlyList<byte[]> messages;

        lock (_controlsGate)
        {
            messages = _MIDIReader.Append(received.Data);
        }

        foreach (var message in messages)
        {
            if (message.Length >= 10 && message[0] == 0xF0 && message[1] == 0x00 && message[2] == 0x21 && message[3] == 0x15)
            {
                var responseKey = $"{message[7]:X2}{message[8]:X2}";

                switch (responseKey)
                {
                    case "7303":
                    {
                        CompleteListeners("730300", message);
                        break;
                    }
                    case "7203":
                    {
                        CompleteListeners($"7203{message[9]:X2}", message);
                        break;
                    }
                    case "7204":
                    case "7205":
                    {
                        CompleteListeners($"7204{message[9]:X2}", message);
                        break;
                    }
                    case "7207":
                    case "7208":
                    {
                        CompleteListeners($"{responseKey}{message[9]:X2}", message);
                        break;
                    }
                }
            }

            // A throwing subscriber must not skip the rest of the batch or escape to the transport's timer thread.
            try
            {
                ApplyControls(message);
            }
            catch (Exception exception)
            {
                Trace.TraceError($"An amp control subscriber failed: {exception}");
            }

            try
            {
                RawMessageReceived?.Invoke(message.ToArray());
            }
            catch (Exception exception)
            {
                Trace.TraceError($"An amp raw-message subscriber failed: {exception}");
            }
        }
    }

    private void CompleteListeners(string responseKey, byte[] data)
    {
        var listeners = _listeners.RemoveAll(responseKey);

        foreach (var listener in listeners)
        {
            listener.OnResult(data.ToArray());
        }
    }

    private void FailPendingRequests(Exception exception)
    {
        foreach (var listener in _listeners.TakeAll())
        {
            listener.OnFault(exception);
        }
    }

    private void ValidatePresetIndex(int presetIndex)
    {
        if (presetIndex < 0 || presetIndex >= AvailablePresets || presetIndex > 127)
        {
            throw new ArgumentOutOfRangeException(nameof(presetIndex));
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _manager.DataReceived -= OnDataReceived;
        _manager.StateChanged -= ResetControlsOnDisconnect;

        FailPendingRequests(new ObjectDisposedException(nameof(Amp), "The amp was disposed before it replied."));
    }
}
