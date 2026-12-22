using System.Text.Json;
using Cauce.Payments.Application;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Tests;

public sealed class AuditTrailTests
{
    private static readonly AuditTrail Trail = AuditTrail.Empty
        .Add(1, "Cashier", "Paid", "No. 1, 120.00.")
        .Add(2, "Supervisor", "Refunded", "No. 1.")
        .Add(3, "Supervisor", "Day closed", "Expected 0.00, counted 0.00.");

    [Fact]
    public void An_untouched_history_is_intact() => Assert.Null(Trail.FindBreak(Trail.Seal));

    [Fact]
    public void A_changed_entry_is_found() =>
        Assert.Equal(2, new AuditTrail(Trail.Entries.SetItem(1, Trail.Entries[1] with { Actor = "Nobody" })).FindBreak(Trail.Seal));

    [Fact]
    public void A_removed_entry_is_found() =>
        Assert.Equal(2, new AuditTrail(Trail.Entries.RemoveAt(1)).FindBreak(Trail.Seal));

    [Fact]
    public void A_missing_ending_is_found() =>
        Assert.Equal(3, new AuditTrail(Trail.Entries.RemoveAt(2)).FindBreak(Trail.Seal));

    [Fact]
    public void A_history_rewritten_from_zero_does_not_match_the_seal() =>
        Assert.NotNull(AuditTrail.Empty.Add(1, "Cashier", "Paid", "No. 1, 1.00.").FindBreak(Trail.Seal));

    [Fact]
    public void Archiving_old_entries_keeps_the_chain_whole()
    {
        var recent = Trail.KeepLast(1).Add(4, "Cashier", "Paid", "No. 2, 5.00.");

        Assert.Equal([3, 4], recent.Entries.Select(entry => entry.Position));
        Assert.Null(recent.FindBreak(recent.Seal));
        Assert.Equal(4, new AuditTrail(recent.Entries.RemoveAt(0)).FindBreak(recent.Seal));
    }

    [Fact]
    public void The_state_survives_being_saved_and_read()
    {
        var state = BankState.Empty with { Audit = Trail, AuditSeal = Trail.Seal, DrawerCents = 5 };
        var copy = JsonSerializer.Deserialize(JsonSerializer.Serialize(state, ApiJson.Default.BankState), ApiJson.Default.BankState)!;

        Assert.Equal(5, copy.DrawerCents);
        Assert.Null(copy.Audit.FindBreak(copy.AuditSeal));
    }
}
