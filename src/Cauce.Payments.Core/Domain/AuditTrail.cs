using System.Collections.Immutable;
using System.Globalization;

namespace Cauce.Payments.Domain;

public sealed record AuditEntry(int Position, long AtMs, string Actor, string Action, string Detail, string Previous, string Hash)
{
    internal static string HashOf(int position, long atMs, string actor, string action, string detail, string previous) =>
        Fingerprint.Of(string.Join(
            '\n',
            position.ToString(CultureInfo.InvariantCulture),
            atMs.ToString(CultureInfo.InvariantCulture),
            actor,
            action,
            detail,
            previous));

    internal bool IsConsistent(string previous) =>
        Previous == previous && Hash == HashOf(Position, AtMs, Actor, Action, Detail, Previous);
}

/// <summary>
/// Entries are only added, and each one carries the fingerprint of the one before.
/// Someone could rewrite the whole chain, so the last fingerprint must also be kept
/// in another place. <see cref="FindBreak"/> compares against that copy.
/// </summary>
/// <param name="Start">Fingerprint of the last archived entry. The chain goes on from there.</param>
public sealed record AuditTrail(ImmutableList<AuditEntry> Entries, string Start = PaymentRequest.FirstLink)
{
    public static AuditTrail Empty { get; } = new([]);

    public string Seal => Entries.IsEmpty ? Start : Entries[^1].Hash;

    private int First => Entries.IsEmpty ? 1 : Entries[0].Position;

    public AuditTrail KeepLast(int count) => Entries.Count <= count
        ? this
        : new AuditTrail(Entries.RemoveRange(0, Entries.Count - count), Entries[^(count + 1)].Hash);

    public AuditTrail Add(long atMs, string actor, string action, string detail)
    {
        var position = First + Entries.Count;
        var hash = AuditEntry.HashOf(position, atMs, actor, action, detail, Seal);
        return this with { Entries = Entries.Add(new AuditEntry(position, atMs, actor, action, detail, Seal, hash)) };
    }

    /// <summary>Position of the first altered entry, or null when the history is intact.</summary>
    public int? FindBreak(string trustedSeal)
    {
        var previous = Start;
        var expected = First;
        foreach (var entry in Entries)
        {
            if (entry.Position != expected || !entry.IsConsistent(previous))
            {
                return expected;
            }

            previous = entry.Hash;
            expected++;
        }

        return previous == trustedSeal ? null : expected;
    }
}
