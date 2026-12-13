using System.Buffers.Binary;
namespace Threshold.Core.Bluetooth;

public static class BTUtils
{
    public const int UuidBytes16Bit = 2;
    public const int UuidBytes32Bit = 4;
    public const int UuidBytes128Bit = 16;

    public static readonly Guid BaseUuid = Guid.Parse("00000000-0000-1000-8000-00805F9B34FB");

    public static IReadOnlyList<Guid> ParseServiceUuids(ReadOnlySpan<byte> scanRecord)
    {
        var serviceUuids = new List<Guid>();
        var position = 0;

        while (position < scanRecord.Length)
        {
            var fieldLength = scanRecord[position];

            if (fieldLength == 0)
            {
                break;
            }

            if (position + fieldLength >= scanRecord.Length)
            {
                break;
            }

            var dataType = scanRecord[position + 1];
            var data = scanRecord.Slice(position + 2, fieldLength - 1);
            var uuidLength = GetUuidLength(dataType);

            if (uuidLength != 0)
            {
                for (var offset = 0; offset + uuidLength <= data.Length; offset += uuidLength)
                {
                    var uuidBytes = data.Slice(offset, uuidLength);
                    var uuid = ParseUuid(uuidBytes);

                    serviceUuids.Add(uuid);
                }
            }

            position += fieldLength + 1;
        }

        return serviceUuids;
    }

    private static int GetUuidLength(byte dataType)
    {
        return dataType switch
        {
            0x02 or 0x03 => UuidBytes16Bit,
            0x04 or 0x05 => UuidBytes32Bit,
            0x06 or 0x07 => UuidBytes128Bit,
            _ => 0
        };
    }

    private static Guid ParseUuid(ReadOnlySpan<byte> uuidBytes)
    {
        if (uuidBytes.Length == UuidBytes16Bit)
        {
            var value = BinaryPrimitives.ReadUInt16LittleEndian(uuidBytes);

            return Guid.Parse($"{value:X8}-0000-1000-8000-00805F9B34FB");
        }

        if (uuidBytes.Length == UuidBytes32Bit)
        {
            var value = BinaryPrimitives.ReadUInt32LittleEndian(uuidBytes);

            return Guid.Parse($"{value:X8}-0000-1000-8000-00805F9B34FB");
        }

        if (uuidBytes.Length == UuidBytes128Bit)
        {
            var bytes = uuidBytes.ToArray();

            Array.Reverse(bytes);

            return Guid.ParseExact(Convert.ToHexString(bytes), "N");
        }

        throw new ArgumentException("UUID must contain 2, 4, or 16 bytes.", nameof(uuidBytes));
    }
}
