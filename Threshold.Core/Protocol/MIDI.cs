namespace Threshold.Core.Protocol;

public static class MIDI
{
    public const string SetTunerOff = "B03400";
    public const string SetTunerOn = "B03401";

    public static class Command
    {
        public const string ControlChange = "B0";
        public const string PresetChange = "C0";
        public const string Tuner = "A0";
    }

    public static class Subcommand
    {
        public const string Tuner = "34";
    }

    public static class State
    {
        public const string Off = "00";
        public const string On = "01";
    }
}