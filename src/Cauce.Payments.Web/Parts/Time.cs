using System.Globalization;

namespace Cauce.Payments.Web.Parts;

internal static class Time
{
    public static string Of(long atMs) =>
        DateTimeOffset.FromUnixTimeMilliseconds(atMs).ToLocalTime().ToString("h:mm tt", CultureInfo.InvariantCulture);
}
