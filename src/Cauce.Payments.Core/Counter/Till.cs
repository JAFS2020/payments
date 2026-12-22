using Cauce.Payments.Application;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Counter;

public sealed record Exchange(int Id, string Method, string Path, int Status);

public sealed record Undoable(string Text, CancellationTokenSource Cancellation);

public enum Lesson
{
    TypeAmount,
    PressPay,
    Unplug,
    SellOffline,
    PlugIn,
    Finished,
}

/// <summary>
/// The cash register. It takes payments with or without the bank and sends the
/// saved ones in order. It knows nothing about browsers, so tests can drive it.
/// </summary>
public sealed class Till(IDeviceVault vault, PaymentClient client, TimeProvider clock, PaymentPolicy policy)
{
    private const long MaxTyped = 99_999_999;
    private const int ExchangesShown = 6;
    private const int MaxWaiting = 100;
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(4);

    private readonly List<SealedPayment> _waiting = [];
    private readonly List<Exchange> _exchanges = [];
    private int _exchangeCount;
    private SealedPayment? _last;

    public event Action? Changed;

    /// <summary>Time that each request takes and time to change your mind.</summary>
    public (TimeSpan Request, TimeSpan Undo) Pace { get; init; } = (TimeSpan.FromMilliseconds(350), TimeSpan.FromSeconds(4));

    public string Device { get; private set; } = "";

    public Role Role { get; private set; } = Role.Cashier;

    public PaymentMethod Method { get; private set; } = PaymentMethod.Card;

    public long TypedCents { get; private set; }

    public bool IsOnline { get; private set; } = true;

    public bool IsBankSilent { get; private set; }

    public bool IsBlocked { get; private set; }

    public bool IsSending { get; private set; }

    public string Message { get; private set; } = "Type an amount and press Pay.";

    public Lesson Lesson { get; private set; }

    public Undoable? Undoable { get; private set; }

    public IReadOnlyList<Payment> Payments { get; private set; } = [];

    public IReadOnlyList<SealedPayment> Waiting => _waiting;

    public IReadOnlyList<Exchange> Exchanges => _exchanges;

    public IReadOnlyList<SealedPayment> Duplicates { get; private set; } = [];

    /// <param name="samples">Payments for the first visit. They follow the same path as any other.</param>
    public async Task OpenAsync(bool isOnline, IReadOnlyList<Sale> samples)
    {
        IsOnline = isOnline;
        _waiting.AddRange(await vault.GetWaitingAsync());
        var registered = await client.RegisterAsync(await vault.GetPublicKeyAsync());
        Device = registered.Value?.Device ?? "";
        await RefreshAsync();

        if (Payments.Count == 0 && _waiting.Count == 0)
        {
            foreach (var sale in samples)
            {
                var payment = await vault.SealAsync(sale, Role.Cashier);
                await client.SubmitAsync(payment);
                await vault.ForgetAsync(payment.Payment.Request.Sequence);
            }

            await RefreshAsync();
        }

        _exchanges.Clear();
        client.Answered += WriteDown;
        if (_waiting.Count > 0)
        {
            Say("Found saved payments.");
            await SendWaitingAsync();
        }
    }

    public void Type(int digit)
    {
        if ((TypedCents * 10) + digit <= MaxTyped)
        {
            TypedCents = (TypedCents * 10) + digit;
        }

        Learn(Lesson.TypeAmount);
        Changed?.Invoke();
    }

    public void Clear()
    {
        TypedCents = 0;
        Changed?.Invoke();
    }

    public void Choose(PaymentMethod method)
    {
        Method = method;
        Changed?.Invoke();
    }

    public void TurnKey(Role role)
    {
        Role = role;
        Changed?.Invoke();
    }

    /// <summary>Tells what to do on the screen that has just opened, unless something is happening.</summary>
    public void Prompt(string message)
    {
        if (Undoable is null && !IsSending)
        {
            Say(message);
        }
    }

    public async Task PayAsync()
    {
        var isOffline = !IsOnline || IsBankSilent;
        if (FindObstacle(isOffline) is { } obstacle)
        {
            Say(obstacle);
            return;
        }

        var sale = new Sale(TypedCents, Method, clock.GetUtcNow().ToUnixTimeMilliseconds(), isOffline);
        TypedCents = 0;
        try
        {
            _last = await vault.SealAsync(sale, Role);
        }
        catch (InvalidOperationException)
        {
            TypedCents = sale.Cents;
            Say("This device could not save it. Nothing was charged.");
            return;
        }

        _waiting.Add(_last);
        Learn(isOffline ? Lesson.SellOffline : Lesson.PressPay);
        Say(isOffline ? "Saved, locked and signed on this device." : "Sending...");
        await SendWaitingAsync();
    }

    /// <summary>The classic double tap: the same payment reaches the bank twice.</summary>
    public async Task SendLastAgainAsync()
    {
        if (_last is not { } last)
        {
            Say("Take a payment first.");
            return;
        }

        if (!IsOnline || _waiting.Contains(last))
        {
            Say("It is already saved. It will be sent once.");
            return;
        }

        var answer = await client.SubmitAsync(last);
        if (answer.Status == 409)
        {
            Duplicates = [last, .. Duplicates.Take(2)];
        }

        Say(answer.IsLost ? "The bank is not answering." : answer.Problem ?? "Sent.");
    }

    public Task ConnectAsync(bool isOnline)
    {
        if (IsOnline == isOnline)
        {
            return Task.CompletedTask;
        }

        IsOnline = isOnline;
        IsBankSilent = false;
        Learn(isOnline ? Lesson.PlugIn : Lesson.Unplug);
        Say(isOnline
            ? _waiting.Count > 0 ? "Back online. Sending what was saved..." : "Back online."
            : "Unplugged. Keep selling.");
        return SendWaitingAsync();
    }

    public Task RefundAsync(Payment payment, long cents)
    {
        // One key per intention: if the answer is lost, trying again cannot return the money twice.
        var command = new RefundPayment(Guid.NewGuid().ToString(), cents);
        return AfterPauseAsync(
            $"Returning {Money.Format(cents)}...",
            async () => await client.RefundAsync(Role, payment.Number, command));
    }

    public Task DecideAsync(Payment payment, bool approve) => AfterPauseAsync(
        approve ? $"Approving {Money.Format(payment.Request.Cents)}..." : $"Declining {Money.Format(payment.Request.Cents)}...",
        async () => await client.DecideAsync(Role, payment.Number, approve));

    public void Undo() => Undoable?.Cancellation.Cancel();

    public async Task<Answer<DayClosed>?> CloseDayAsync(long countedCents)
    {
        if (!CanAskBank())
        {
            return null;
        }

        if (_waiting.Count > 0)
        {
            Say("Some payments are still waiting to be sent.");
            return null;
        }

        var answer = await client.CloseDayAsync(Role, countedCents);
        Say(answer.Problem ?? "Day closed.");
        return answer;
    }

    public async Task ChangeAccessAsync(bool allowed)
    {
        if (!CanAskBank())
        {
            return;
        }

        var answer = await client.ChangeAccessAsync(Role, Device, allowed);
        if (answer.Value is null)
        {
            Say(answer.Problem ?? "Nothing changed.");
            return;
        }

        IsBlocked = !allowed;
        Say(allowed ? "This device can charge again." : "Blocked. The bank refuses every payment from this device.");
        await SendWaitingAsync();
    }

    public Task<Answer<AuditReport>> AuditAsync() => client.AuditAsync(Role);

    private string? FindObstacle(bool isOffline)
    {
        if (TypedCents == 0)
        {
            return "Type an amount first.";
        }

        if (Role == Role.Auditor)
        {
            return "Auditors can look, but they cannot charge.";
        }

        if (_waiting.Count >= MaxWaiting)
        {
            return "Too many are waiting. Connect to continue.";
        }

        if (!isOffline || Method == PaymentMethod.Cash)
        {
            return null;
        }

        if (TypedCents > policy.MaxOfflineCardCents)
        {
            return $"Without internet, the card limit is {Money.Format(policy.MaxOfflineCardCents)}.";
        }

        var atRisk = _waiting
            .Select(waiting => waiting.Payment.Request)
            .Where(request => request.Method == PaymentMethod.Card)
            .Sum(request => request.Cents);
        return atRisk + TypedCents > policy.MaxOfflineTotalCents
            ? "Too much is waiting. Connect or take cash."
            : null;
    }

    private bool CanAskBank()
    {
        if (!IsOnline)
        {
            Say("This needs the bank. Connect first.");
        }

        return IsOnline;
    }

    private async Task SendWaitingAsync()
    {
        if (IsSending)
        {
            return;
        }

        IsSending = true;
        var (sent, attempts) = (0, 0);
        Payment? charged = null;
        try
        {
            while (IsOnline && _waiting.Count > 0)
            {
                Changed?.Invoke();
                await Task.Delay(Pace.Request, clock);
                if (!IsOnline)
                {
                    break;
                }

                var next = _waiting[0];
                var answer = await client.SubmitAsync(next);
                if (answer.IsLost)
                {
                    IsBankSilent = true;
                    Say("The bank is not answering. Payments are safe here. Trying again...");
                    await Task.Delay(PauseAfter(++attempts), clock);
                    continue;
                }

                (IsBankSilent, attempts) = (false, 0);
                await RefreshAsync();
                IsBlocked = answer.Status == 403;
                if (answer.Value is null && !IsAtBank(next))
                {
                    // Kept on the device: a person has to look at it.
                    Say($"{answer.Problem} The payment is kept here.");
                    return;
                }

                // Forgotten only after the bank has it, so a cut in between loses nothing.
                await vault.ForgetAsync(next.Payment.Request.Sequence);
                _waiting.RemoveAt(0);
                charged = answer.Value;
                sent++;
            }
        }
        finally
        {
            IsSending = false;
            Changed?.Invoke();
        }

        if (sent > 1)
        {
            Say($"{sent} payments sent in order, none twice.");
        }
        else if (sent == 1)
        {
            Say(charged?.Reason ?? "It was already charged. Nothing was charged again.");
        }
    }

    private static TimeSpan PauseAfter(int attempts)
    {
        var pause = TimeSpan.FromMilliseconds(500 * Math.Pow(2, Math.Min(attempts, 10)));
        return pause < LongestPause ? pause : LongestPause;
    }

    private bool IsAtBank(SealedPayment payment) =>
        Payments.Any(known => known.Request.Key == payment.Payment.Request.Key);

    /// <summary>People undo faster than they read a question, so there is a pause instead of a dialog.</summary>
    private async Task AfterPauseAsync(string text, Func<Task<Answer<Payment>>> action)
    {
        if (Undoable is not null || !CanAskBank())
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        if (Role == Role.Supervisor)
        {
            Undoable = new Undoable(text, cancellation);
            Say(text);
            try
            {
                await Task.Delay(Pace.Undo, clock, cancellation.Token);
            }
            catch (TaskCanceledException)
            {
                Say("Undone. Nothing happened.");
                return;
            }
            finally
            {
                Undoable = null;
            }
        }

        var answer = await action();
        if (answer.IsLost)
        {
            answer = await action();
        }

        await RefreshAsync();
        Say(answer.IsLost ? "The bank is not answering. Try again later." : answer.Problem ?? answer.Value?.Reason ?? "Done.");
    }

    private async Task RefreshAsync()
    {
        if ((await client.ListAsync(Role)).Value is { } payments)
        {
            Payments = payments;
        }
    }

    private void Learn(Lesson done)
    {
        if (Lesson == done)
        {
            Lesson++;
        }
    }

    private void Say(string message)
    {
        Message = message;
        Changed?.Invoke();
    }

    private void WriteDown(string method, string path, int status)
    {
        if (method == "GET")
        {
            return;
        }

        _exchanges.Insert(0, new Exchange(++_exchangeCount, method, path, status));
        if (_exchanges.Count > ExchangesShown)
        {
            _exchanges.RemoveAt(ExchangesShown);
        }

        Changed?.Invoke();
    }
}
