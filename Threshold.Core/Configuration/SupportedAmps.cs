using System.Globalization;
using Threshold.Core.Models.Amplifier;

namespace Threshold.Core.Configuration;

public static partial class SupportedAmps
{
    public static DateTimeOffset LastUpdated { get; } = DateTimeOffset.Parse("2022-03-09T10:27:00.6929101+00:00", CultureInfo.InvariantCulture);

    public static SupportedAmp CODE1 { get; } = new("CODE1", "1802", ["CODE V01", "CODE V02"], true, LastUpdated);

    public static SupportedAmp CODE_LTE { get; } = new("CODE_LTE", "3923CF40-7316-429A-5C41-7E7DC49A8314", ["CODE LTE"], false, LastUpdated);

    public static IReadOnlyList<SupportedAmp> All { get; } = [CODE1, CODE_LTE];
}
