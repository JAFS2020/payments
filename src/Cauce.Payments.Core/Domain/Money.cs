using System.Globalization;
using System.Text.RegularExpressions;

namespace Cauce.Payments.Domain;

public static partial class Money
{
    /// <summary>Amounts are whole cents everywhere. Decimals exist only on the screen.</summary>
    public static string Format(long cents) => (cents / 100m).ToString("#,0.00", CultureInfo.InvariantCulture);

    /// <summary>Reads what a person types. It accepts a dot or a comma before the cents.</summary>
    public static long? Parse(string? text)
    {
        var match = Typed().Match(text?.Trim() ?? "");
        if (!match.Success)
        {
            return null;
        }

        var cents = match.Groups["cents"].Value.PadRight(2, '0');
        return (long.Parse(match.Groups["whole"].ValueSpan, CultureInfo.InvariantCulture) * 100)
            + long.Parse(cents, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"^(?<whole>[0-9]{1,9})([.,](?<cents>[0-9]{1,2}))?$", RegexOptions.CultureInvariant)]
    private static partial Regex Typed();
}
