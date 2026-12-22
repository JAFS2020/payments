using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cauce.Payments.Counter;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Application;

public enum Role
{
    Cashier,
    Supervisor,
    Auditor,
}

public sealed record RegisterDevice(string PublicKey);

public sealed record DeviceRegistered(string Device);

public sealed record ChangeAccess(bool Allowed);

public sealed record SubmitPayment(string Device, PaymentRequest Request, string Signature);

public sealed record DecidePayment(bool Approve);

public sealed record RefundPayment(string Key, long Cents);

public sealed record CloseDay(long CountedCents);

public sealed record DayClosed(long ExpectedCents, long CountedCents)
{
    public long DifferenceCents => CountedCents - ExpectedCents;
}

public sealed record AuditReport(IReadOnlyList<AuditEntry> Entries, int? BrokenAt);

public sealed record ApiProblem(int Status, string Title);

public sealed record DeviceState(string PublicKey, int Sequence, string Link, bool Blocked = false);

/// <summary>Everything the bank remembers. It is immutable, so a failed step leaves no trace.</summary>
public sealed record BankState(
    ImmutableDictionary<string, DeviceState> Devices,
    ImmutableList<Payment> Payments,
    ImmutableList<string> UsedKeys,
    AuditTrail Audit,
    string AuditSeal,
    long DrawerCents)
{
    public static BankState Empty { get; } = new(
        ImmutableDictionary<string, DeviceState>.Empty, [], [], AuditTrail.Empty, AuditTrail.Empty.Seal, 0);

    /// <summary>
    /// Memory is not endless, so old records leave the active set. Payments on hold
    /// stay until someone decides. An old payment still cannot be repeated, because
    /// its place in the chain of the device is taken.
    /// </summary>
    public BankState KeepRecent(int count)
    {
        var excess = Payments.Count - count;
        return this with
        {
            Payments = excess <= 0
                ? Payments
                : Payments.RemoveRange(Payments.Where(payment => payment.Status != PaymentStatus.InReview).Take(excess)),
            UsedKeys = UsedKeys.Count <= count * 2 ? UsedKeys : UsedKeys.RemoveRange(0, UsedKeys.Count - (count * 2)),
            Audit = Audit.KeepLast(count),
        };
    }
}

/// <summary>Generated at build time: smaller and faster in the browser than reflection.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(RegisterDevice))]
[JsonSerializable(typeof(DeviceRegistered))]
[JsonSerializable(typeof(ChangeAccess))]
[JsonSerializable(typeof(SubmitPayment))]
[JsonSerializable(typeof(SealedPayment))]
[JsonSerializable(typeof(IReadOnlyList<SealedPayment>))]
[JsonSerializable(typeof(Sale))]
[JsonSerializable(typeof(DecidePayment))]
[JsonSerializable(typeof(RefundPayment))]
[JsonSerializable(typeof(CloseDay))]
[JsonSerializable(typeof(DayClosed))]
[JsonSerializable(typeof(AuditReport))]
[JsonSerializable(typeof(ApiProblem))]
[JsonSerializable(typeof(Payment))]
[JsonSerializable(typeof(IReadOnlyList<Payment>))]
[JsonSerializable(typeof(BankState))]
public sealed partial class ApiJson : JsonSerializerContext;
