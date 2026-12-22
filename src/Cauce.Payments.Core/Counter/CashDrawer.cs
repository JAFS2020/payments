namespace Cauce.Payments.Counter;

public sealed record CashPile(long Cents, int Count);

/// <summary>
/// The real notes and coins. The bank only knows how much there should be, so
/// taking something out shows up when the day is closed.
/// </summary>
public sealed class CashDrawer
{
    private static readonly long[] Values = [10_000, 5_000, 2_000, 1_000, 500, 100, 50, 10, 1];

    private long _filledWith = -1;

    public IReadOnlyList<CashPile> Piles { get; private set; } = [];

    public long TotalCents => Piles.Sum(pile => pile.Cents * pile.Count);

    /// <summary>Filling it again with the same amount does not put back what was taken.</summary>
    public void Fill(long cents)
    {
        if (cents == _filledWith)
        {
            return;
        }

        var taken = _filledWith < 0 ? 0 : _filledWith - TotalCents;
        _filledWith = cents;
        var rest = Math.Max(0, cents - (cents == 0 ? 0 : taken));
        var piles = new List<CashPile>();
        foreach (var value in Values)
        {
            piles.Add(new CashPile(value, (int)(rest / value)));
            rest %= value;
        }

        Piles = piles;
    }

    public void TakeOne(long value) =>
        Piles = [.. Piles.Select(pile => pile.Cents == value && pile.Count > 0 ? pile with { Count = pile.Count - 1 } : pile)];
}
