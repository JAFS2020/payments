using System.Collections.Immutable;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Application;

/// <summary>
/// Use cases of the payment system. The same class runs in the API and in the
/// browser. Requests are handled one at a time, so two of them can never spend
/// the same money.
/// </summary>
public sealed class Bank(IBankStore store, ISignatureVerifier signatures, TimeProvider clock, PaymentPolicy policy) : IDisposable
{
    private const int LongestKey = 64;
    private const int RecordsKept = 500;

    private readonly SemaphoreSlim _turn = new(1, 1);

    public void Dispose() => _turn.Dispose();

    public Task<Outcome<DeviceRegistered>> RegisterAsync(RegisterDevice command) => HandleAsync<DeviceRegistered>(state =>
    {
        if (command.PublicKey is not { Length: > 0 and <= 512 })
        {
            return (state, Problem.Invalid("The device did not send its key."));
        }

        var id = Fingerprint.Of(command.PublicKey)[..16];
        if (state.Devices.ContainsKey(id))
        {
            return (state, new DeviceRegistered(id));
        }

        var device = new DeviceState(command.PublicKey, 0, PaymentRequest.FirstLink);
        var next = state with { Devices = state.Devices.Add(id, device) };
        return (Record(next, "Device", "Registered", id), new DeviceRegistered(id));
    });

    /// <summary>A lost or stolen device stops charging at once. Its waiting payments are kept.</summary>
    public Task<Outcome<DeviceRegistered>> ChangeAccessAsync(Role role, string id, ChangeAccess command) => HandleAsync<DeviceRegistered>(state =>
    {
        if (role != Role.Supervisor)
        {
            return (state, Problem.Forbidden("Ask a supervisor to block a device."));
        }

        if (!state.Devices.TryGetValue(id, out var device))
        {
            return (state, Problem.NotFound("That device does not exist."));
        }

        var next = state with { Devices = state.Devices.SetItem(id, device with { Blocked = !command.Allowed }) };
        return (Record(next, role.ToString(), command.Allowed ? "Unblocked" : "Blocked", $"Device {id}."), new DeviceRegistered(id));
    });

    public Task<Outcome<Payment>> SubmitAsync(Role role, SubmitPayment command) => HandleAsync<Payment>(async state =>
    {
        if (role == Role.Auditor)
        {
            return (state, Problem.Forbidden("Auditors can look, but they cannot charge."));
        }

        if (!state.Devices.TryGetValue(command.Device, out var device))
        {
            return (state, Problem.Forged("This device is not registered."));
        }

        if (device.Blocked)
        {
            return (state, Problem.Forbidden("This device is blocked."));
        }

        // Nothing in the request is trusted, not even the limits, until the signature is checked.
        var request = command.Request;
        if (!await signatures.IsValidAsync(device.PublicKey, request.ToSignedText(), command.Signature))
        {
            return (Record(state, command.Device, "Rejected", "The signature does not match."), Problem.Forged("Someone changed this payment."));
        }

        if (request.Cents <= 0 || request.Key is not { Length: > 0 and <= LongestKey })
        {
            return (state, Problem.Invalid("Type an amount to charge."));
        }

        if (state.UsedKeys.Contains(request.Key) || request.Sequence <= device.Sequence)
        {
            return (state, Problem.Conflict("Already charged. Nothing was charged again."));
        }

        if (request.Sequence != device.Sequence + 1 || request.Previous != device.Link)
        {
            return (state, Problem.Conflict("A payment is missing before this one."));
        }

        var (status, reason) = policy.Assess(request);
        var payment = new Payment((state.Payments.LastOrDefault()?.Number ?? 0) + 1, request, status, reason);
        var next = state with
        {
            Devices = state.Devices.SetItem(
                command.Device,
                device with { Sequence = request.Sequence, Link = request.LinkFor(command.Signature) }),
            Payments = state.Payments.Add(payment),
            UsedKeys = state.UsedKeys.Add(request.Key),
            DrawerCents = state.DrawerCents + CashIn(payment),
        };
        var detail = $"No. {payment.Number}, {Money.Format(request.Cents)}. {reason}";
        return (Record(next, role.ToString(), status.ToString(), detail), payment);
    });

    public Task<Outcome<Payment>> DecideAsync(Role role, int number, DecidePayment command) =>
        ChangeAsync(role, number, "decide", payment => payment.Decide(command.Approve), key: null, returnedCents: 0);

    public Task<Outcome<Payment>> RefundAsync(Role role, int number, RefundPayment command) =>
        ChangeAsync(role, number, "return money", payment => payment.Refund(command.Cents), command.Key ?? "", command.Cents);

    public Task<Outcome<DayClosed>> CloseDayAsync(Role role, CloseDay command) => HandleAsync<DayClosed>(state =>
    {
        if (role != Role.Supervisor)
        {
            return (state, Problem.Forbidden("Ask a supervisor to close the day."));
        }

        if (command.CountedCents < 0)
        {
            return (state, Problem.Invalid("Count the cash and type the total."));
        }

        if (state.Payments.Any(payment => payment.Status == PaymentStatus.InReview))
        {
            return (state, Problem.Conflict("Some payments still need a decision."));
        }

        var closed = new DayClosed(state.DrawerCents, command.CountedCents);
        var detail = $"Expected {Money.Format(closed.ExpectedCents)}, counted {Money.Format(closed.CountedCents)}.";
        return (Record(state with { DrawerCents = 0 }, role.ToString(), "Day closed", detail), closed);
    });

    public async Task<IReadOnlyList<Payment>> ListAsync() => [.. (await store.LoadAsync()).Payments.Reverse()];

    public async Task<Outcome<AuditReport>> AuditAsync(Role role)
    {
        if (role == Role.Cashier)
        {
            return Problem.Forbidden("Only supervisors and auditors can see the history of changes.");
        }

        var state = await store.LoadAsync();
        return new AuditReport(state.Audit.Entries, state.Audit.FindBreak(state.AuditSeal));
    }

    private Task<Outcome<Payment>> ChangeAsync(
        Role role,
        int number,
        string action,
        Func<Payment, Outcome<Payment>> change,
        string? key,
        long returnedCents) => HandleAsync<Payment>(state =>
    {
        if (role != Role.Supervisor)
        {
            var denied = Record(state, role.ToString(), "Denied", $"Tried to {action} on No. {number}.");
            return (denied, Problem.Forbidden($"Ask a supervisor to {action}."));
        }

        if (key is { Length: 0 or > LongestKey })
        {
            return (state, Problem.Invalid("The request has no valid key."));
        }

        if (key is not null && state.UsedKeys.Contains(key))
        {
            return (state, Problem.Conflict("Already done. Nothing was returned again."));
        }

        var current = state.Payments.Find(payment => payment.Number == number);
        if (current is null)
        {
            return (state, Problem.NotFound("That payment does not exist."));
        }

        var outcome = change(current);
        if (outcome.Value is not { } changed)
        {
            return (state, outcome);
        }

        var next = state with
        {
            Payments = state.Payments.Replace(current, changed),
            UsedKeys = key is null ? state.UsedKeys : state.UsedKeys.Add(key),
            DrawerCents = state.DrawerCents - (changed.Request.Method == PaymentMethod.Cash ? returnedCents : 0),
        };
        return (Record(next, role.ToString(), changed.Status.ToString(), $"No. {number}. {changed.Reason}"), changed);
    });

    private static long CashIn(Payment payment) =>
        payment is { Status: PaymentStatus.Paid, Request.Method: PaymentMethod.Cash } ? payment.Request.Cents : 0;

    private BankState Record(BankState state, string actor, string action, string detail)
    {
        var audit = state.Audit.Add(clock.GetUtcNow().ToUnixTimeMilliseconds(), actor, action, detail);
        return state with { Audit = audit, AuditSeal = audit.Seal };
    }

    private Task<Outcome<T>> HandleAsync<T>(Func<BankState, (BankState Next, Outcome<T> Outcome)> step)
        where T : class => HandleAsync(state => Task.FromResult(step(state)));

    private async Task<Outcome<T>> HandleAsync<T>(Func<BankState, Task<(BankState Next, Outcome<T> Outcome)>> step)
        where T : class
    {
        await _turn.WaitAsync();
        try
        {
            var state = await store.LoadAsync();
            var (next, outcome) = await step(state);
            if (!ReferenceEquals(next, state))
            {
                await store.SaveAsync(next.KeepRecent(RecordsKept));
            }

            return outcome;
        }
        finally
        {
            _turn.Release();
        }
    }
}
