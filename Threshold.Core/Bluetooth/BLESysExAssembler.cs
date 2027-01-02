namespace Threshold.Core.Bluetooth;

public sealed class BLESysExAssembler : IDisposable
{
    private readonly object _gate = new();
    private readonly MemoryStream _pending = new();
    private readonly TimeSpan _timeout;

    private Guid? _pendingCharacteristicUUID;
    private DateTimeOffset _lastPacketTime;

    public BLESysExAssembler(TimeSpan? timeout = null)
    {
        _timeout = timeout ?? TimeSpan.FromMilliseconds(100);
    }

    public IReadOnlyList<BLEDataMessage> Append(ReadOnlySpan<byte> packet, Guid characteristicUUID, DateTimeOffset receivedAt)
    {
        lock (_gate)
        {
            var messages = new List<BLEDataMessage>();

            if (packet.IsEmpty)
            {
                return messages;
            }

            if (_pending.Length > 0 && receivedAt - _lastPacketTime >= _timeout)
            {
                messages.Add(FlushPending());
            }

            if (_pending.Length > 0 && packet[0] == 0xF0)
            {
                messages.Add(FlushPending());
            }

            if (_pending.Length == 0 && packet[0] != 0xF0)
            {
                messages.Add(new BLEDataMessage(characteristicUUID, packet.ToArray()));

                return messages;
            }

            if (_pending.Length == 0)
            {
                _pendingCharacteristicUUID = characteristicUUID;
            }

            _pending.Write(packet);
            _lastPacketTime = receivedAt;

            if (packet.Contains((byte)0xF7))
            {
                messages.Add(FlushPending());
            }

            return messages;
        }
    }

    public BLEDataMessage? FlushExpired(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (_pending.Length == 0 || now - _lastPacketTime < _timeout)
            {
                return null;
            }

            return FlushPending();
        }
    }

    public BLEDataMessage? Flush()
    {
        lock (_gate)
        {
            if (_pending.Length == 0)
            {
                return null;
            }

            return FlushPending();
        }
    }

    private BLEDataMessage FlushPending()
    {
        var message = new BLEDataMessage(_pendingCharacteristicUUID!.Value, _pending.ToArray());

        _pending.SetLength(0);
        _pendingCharacteristicUUID = null;

        return message;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _pending.Dispose();
        }
    }
}
