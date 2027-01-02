using System.Globalization;
using System.Text;
using Threshold.Core.Models.Amplifier;
namespace Threshold.Core.Amplifier;

public static class AmpInfoCodec
{
    private const int FirmwareStart = 24;
    private const int FirmwareEntryLength = 5;

    public static AmpDeviceInfo DecodeDeviceInfo(ReadOnlySpan<byte> reply)
    {
        ValidateMarshallReply(reply, FirmwareStart + 1, 0x11);

        var firmwareCount = reply[23];
        var firmwareEnd = FirmwareStart + firmwareCount * FirmwareEntryLength;

        if (firmwareEnd > reply.Length - 1)
        {
            throw new FormatException("The amp firmware version table is incomplete.");
        }

        var serialNumber = Encoding.Latin1.GetString(reply.Slice(9, 10));
        var familyId = (int)reply[4];
        var modelId = (int)reply[5];
        var deviceId = (int)reply[6];

        // Gateway overrides the reported model IDs for these two serial numbers.
        (familyId, modelId, deviceId) = serialNumber switch
        {
            "V0100040D3" => (48, 16, 3),
            "V0200EFD2H" => (48, 16, 4),
            _ => (familyId, modelId, deviceId)
        };

        var hardwareVersion = new VersionModel(reply[19], reply[20]);
        var bootloaderVersion = new VersionModel(reply[21], reply[22]);

        VersionModel? MCUVersion = null;
        VersionModel? DSPVersion = null;
        VersionModel? bluetoothVersion = null;

        for (var offset = FirmwareStart; offset < firmwareEnd; offset += FirmwareEntryLength)
        {
            var version = new VersionModel(reply[offset + 3], reply[offset + 4]);

            switch (reply[offset])
            {
                case 0x01:
                    MCUVersion = version;
                    break;
                case 0x21:
                    DSPVersion = version;
                    break;
                case 0x31:
                    bluetoothVersion = version;
                    break;
            }
        }

        return new AmpDeviceInfo(familyId, modelId, deviceId, serialNumber, hardwareVersion, bootloaderVersion)
        {
            MCUVersion = MCUVersion,
            DSPVersion = DSPVersion,
            BluetoothVersion = bluetoothVersion
        };
    }

    public static VersionModel DecodeBluetoothVersion(ReadOnlySpan<byte> reply)
    {
        ValidateMarshallReply(reply, 21, 0x62);

        if (reply[8] != 0x03 || reply[9] != 0x04)
        {
            throw new FormatException("The packet is not a Bluetooth version reply.");
        }

        var versionText = Encoding.Latin1.GetString(reply.Slice(10, 10));
        var parts = versionText.Replace("v", "", StringComparison.OrdinalIgnoreCase).Trim('\0', ' ').Split('.');

        if (parts.Length != 2 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor))
        {
            throw new FormatException("The Bluetooth version is invalid.");
        }

        return new VersionModel(major, minor);
    }

    private static void ValidateMarshallReply(ReadOnlySpan<byte> reply, int minimumLength, byte command)
    {
        if (reply.Length < minimumLength)
        {
            throw new FormatException("The amp reply is incomplete.");
        }

        if (reply[0] != 0xF0 || reply[1] != 0x00 || reply[2] != 0x21 || reply[3] != 0x15 || reply[7] != command || reply[^1] != 0xF7)
        {
            throw new FormatException("The packet does not match the expected Marshall SysEx reply.");
        }
    }
}
