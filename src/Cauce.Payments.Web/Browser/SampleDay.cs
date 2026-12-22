using Cauce.Payments.Counter;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Web.Browser;

/// <summary>A few sales so the first visit does not find an empty shop. Always the same ones.</summary>
internal static class SampleDay
{
    private static readonly (long Cents, PaymentMethod Method)[] Sales =
    [
        (4_550, PaymentMethod.Cash),
        (1_890, PaymentMethod.Card),
        (26_000, PaymentMethod.Cash),
        (340_000, PaymentMethod.Card),
        (12_000, PaymentMethod.Card),
    ];

    public static IReadOnlyList<Sale> Create(TimeProvider clock)
    {
        var now = clock.GetUtcNow();
        return [.. Sales.Select((sale, index) => new Sale(
            sale.Cents,
            sale.Method,
            now.AddMinutes(-9 * (Sales.Length - index)).ToUnixTimeMilliseconds(),
            Offline: false))];
    }
}
