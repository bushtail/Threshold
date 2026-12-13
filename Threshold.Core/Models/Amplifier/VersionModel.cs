namespace Threshold.Core.Models.Amplifier;

public sealed record VersionModel(int Major, int Minor)
{
    public static VersionModel? Create(int? major, int? minor) => major.HasValue && minor.HasValue ? new VersionModel(major.Value, minor.Value) : null;

    public bool IsHigherOrEqualTo(int major, int minor) => Major > major || Major == major && Minor >= minor;

    public override string ToString() => $"{Major}.{Minor}";
}