namespace Threshold.Core.Storage;

public sealed class DBMetadata(int databaseVersion)
{
    public int DatabaseVersion { get; } = databaseVersion;
}
