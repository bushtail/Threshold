namespace Threshold.Core.Protocol;

public sealed class MIDIMessageReader
{
    private readonly List<byte> _pending = new();

    private byte _runningStatus;
    private int _expectedLength;
    private bool _readingSysEx;

    public IReadOnlyList<byte[]> Append(ReadOnlySpan<byte> data)
    {
        var messages = new List<byte[]>();

        foreach (var value in data)
        {
            if (value >= 0xF8)
            {
                // Real-time bytes can arrive between any two bytes of another message.
                messages.Add([value]);
                continue;
            }

            if (_readingSysEx)
            {
                switch (value)
                {
                    case 0xF7:
                    {
                        _pending.Add(value);
                        messages.Add(_pending.ToArray());
                        ClearPending();
                        continue;
                    }
                    case < 0x80:
                    {
                        _pending.Add(value);
                        continue;
                    }
                    default:
                    {
                        // A new status byte interrupts an unfinished SysEx message.
                        ClearPending();
                        break;
                    }
                }
            }

            if (value >= 0x80)
            {
                StartMessage(value);

                if (_expectedLength == 1)
                {
                    messages.Add(_pending.ToArray());
                    ClearPending();
                }

                continue;
            }

            if (_pending.Count == 0)
            {
                if (_runningStatus == 0)
                {
                    continue;
                }

                StartMessage(_runningStatus);
            }

            _pending.Add(value);

            if (_pending.Count == _expectedLength)
            {
                messages.Add(_pending.ToArray());
                ClearPending();
            }
        }

        return messages;
    }

    public void Reset()
    {
        ClearPending();
        _runningStatus = 0;
    }

    private void StartMessage(byte status)
    {
        ClearPending();

        _runningStatus = status < 0xF0 ? status : (byte)0;

        if (status == 0xF0)
        {
            _readingSysEx = true;
            _pending.Add(status);
            return;
        }

        _expectedLength = GetMessageLength(status);

        if (_expectedLength > 0)
        {
            _pending.Add(status);
        }
    }

    private void ClearPending()
    {
        _pending.Clear();
        _expectedLength = 0;
        _readingSysEx = false;
    }

    private static int GetMessageLength(byte status)
    {
        return status switch
        {
            >= 0x80 and <= 0xBF => 3,
            >= 0xC0 and <= 0xDF => 2,
            >= 0xE0 and <= 0xEF => 3,
            0xF1 or 0xF3 => 2,
            0xF2 => 3,
            0xF6 => 1,
            _ => 0
        };
    }
}
