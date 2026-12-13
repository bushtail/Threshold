using System.Globalization;
namespace Threshold.Core.Protocol;

public static class SysEx
{
    public const string StartByte = "F0";
    public const string EndByte = "F7";
    public const string MarshallId = "002115";
    public const string MarshallPrefix = "0021157F7F7F";

    public const string FamilyIdAny = "7F";
    public const string ModelIdAny = "7F";
    public const string DeviceIdAny = "7F";

    public const string GetDeviceInfo = "F00021157F7F7F10F7";
    public const string GetBluetoothVersion = "F00021157F7F7F620104F7";

    public static string GetPresetName(int presetIndex) => $"F00021157F7F7F7207{presetIndex.ToString("x2", CultureInfo.InvariantCulture)}F7";

    public static string Get3PresetNames(int startPresetIndex) => $"F00021157F7F7F7208{startPresetIndex.ToString("x2", CultureInfo.InvariantCulture)}F7";

    public static class Command
    {
        public const string IndexedPreset = "72";
        public const string ActivePreset = "73";
        public const string GetDeviceInfo = "10";
        public const string GetDeviceInfoResponse = "11";
        public const string Bluetooth = "62";
    }

    public static class Subcommand
    {
        public const string Get = "01";
        public const string Set = "02";
        public const string GetReply = "03";
        public const string SetReplyOk = "04";
        public const string SetReplyError = "05";
        public const string Get1Name = "07";
        public const string Get3Names = "08";
    }

    public static class Bluetooth
    {
        public const string Address = "03";
        public const string Version = "04";
    }
}