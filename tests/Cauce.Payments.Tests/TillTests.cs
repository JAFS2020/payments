using Cauce.Payments.Api;
using Cauce.Payments.Application;
using Cauce.Payments.Counter;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Tests;

public sealed class TillTests : IDisposable
{
    private readonly FakeVault _vault = new();
    private readonly Bank _bank = new(new MemoryBankStore(), new EcdsaVerifier(), TimeProvider.System, PaymentPolicy.Default);
    private readonly FlakyApi _api;

    public TillTests() => _api = new FlakyApi(new ApiRouter(_bank));

    public void Dispose()
    {
        _bank.Dispose();
        _vault.Dispose();
    }

    [Fact]
    public async Task Offline_payments_are_sent_in_order_and_once()
    {
        var till = await OpenAsync();
        await till.ConnectAsync(false);
        await ChargeAsync(till, 1_000);
        await ChargeAsync(till, 2_000);
        Assert.Equal(2, till.Waiting.Count);

        await till.ConnectAsync(true);

        Assert.Empty(till.Waiting);
        Assert.Empty(await _vault.GetWaitingAsync());
        Assert.Equal([1_000, 2_000], till.Payments.Reverse().Select(payment => payment.Request.Cents));
    }

    [Fact]
    public async Task A_lost_answer_never_charges_twice()
    {
        var till = await OpenAsync();
        _api.AnswersToLose = 1;

        await ChargeAsync(till, 1_000);

        Assert.Single(till.Payments);
        Assert.Empty(till.Waiting);
        Assert.False(till.IsBankSilent);
        Assert.Contains("already charged", till.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Payments_saved_before_a_power_cut_are_sent_after_it()
    {
        var till = await OpenAsync();
        await till.ConnectAsync(false);
        await ChargeAsync(till, 1_000);

        var restarted = await OpenAsync();

        Assert.Single(restarted.Payments);
        Assert.Empty(restarted.Waiting);
    }

    [Fact]
    public async Task Offline_cards_have_a_limit_but_cash_does_not()
    {
        var till = await OpenAsync();
        await till.ConnectAsync(false);
        await ChargeAsync(till, 50_001);
        Assert.Empty(till.Waiting);
        for (var i = 0; i < 5; i++)
        {
            till.Clear();
            await ChargeAsync(till, 50_000);
        }

        Assert.Equal(4, till.Waiting.Count);
        till.Clear();
        till.Choose(PaymentMethod.Cash);
        await ChargeAsync(till, 60_000);
        Assert.Equal(5, till.Waiting.Count);
    }

    [Fact]
    public async Task A_refund_can_be_undone_before_it_leaves()
    {
        var till = await OpenAsync(undo: TimeSpan.FromMinutes(1));
        await ChargeAsync(till, 1_000);
        till.TurnKey(Role.Supervisor);

        var refund = till.RefundAsync(till.Payments[0], 1_000);
        till.Undo();
        await refund;

        Assert.Equal(PaymentStatus.Paid, till.Payments[0].Status);
        Assert.Null(till.Undoable);
    }

    [Fact]
    public async Task A_refund_whose_answer_is_lost_returns_the_money_once()
    {
        var till = await OpenAsync();
        await ChargeAsync(till, 1_000);
        till.TurnKey(Role.Supervisor);
        _api.AnswersToLose = 1;

        await till.RefundAsync(till.Payments[0], 400);

        Assert.Equal(400, till.Payments[0].RefundedCents);
    }

    [Fact]
    public async Task A_blocked_device_keeps_its_payments_until_it_is_unblocked()
    {
        var till = await OpenAsync();
        till.TurnKey(Role.Supervisor);
        await till.ChangeAccessAsync(false);
        await ChargeAsync(till, 1_000);
        Assert.Single(till.Waiting);
        Assert.True(till.IsBlocked);

        await till.ChangeAccessAsync(true);

        Assert.Empty(till.Waiting);
        Assert.Single(till.Payments);
    }

    [Fact]
    public async Task A_note_taken_from_the_drawer_shows_up_at_closing()
    {
        var till = await OpenAsync();
        till.Choose(PaymentMethod.Cash);
        await ChargeAsync(till, 25_050);
        var drawer = new CashDrawer();
        drawer.Fill(25_050);
        drawer.TakeOne(10_000);
        drawer.Fill(25_050);
        till.TurnKey(Role.Supervisor);

        var closed = await till.CloseDayAsync(drawer.TotalCents);

        Assert.Equal(-10_000, closed?.Value?.DifferenceCents);
    }

    [Fact]
    public async Task A_double_tap_is_answered_without_charging_again()
    {
        var till = await OpenAsync();
        await ChargeAsync(till, 1_000);

        await till.SendLastAgainAsync();

        Assert.Single(till.Payments);
        Assert.Single(till.Duplicates);
    }

    [Fact]
    public async Task Thousands_of_payments_do_not_fill_the_memory()
    {
        var store = new MemoryBankStore();
        using var bank = new Bank(store, new EcdsaVerifier(), TimeProvider.System, PaymentPolicy.Default);
        using var device = new TestDevice();
        await bank.RegisterAsync(new RegisterDevice(device.PublicKey));
        var first = device.Sign(100);
        await bank.SubmitAsync(Role.Cashier, first);
        for (var i = 0; i < 3_000; i++)
        {
            await bank.SubmitAsync(Role.Cashier, device.Sign(100));
        }

        var state = await store.LoadAsync();
        Assert.Equal((500, 1_000, 500), (state.Payments.Count, state.UsedKeys.Count, state.Audit.Entries.Count));
        Assert.Equal(3_001, state.Payments[^1].Number);
        Assert.Null(state.Audit.FindBreak(state.AuditSeal));
        Assert.Equal(ProblemKind.Conflict, (await bank.SubmitAsync(Role.Cashier, first)).Problem?.Kind);
    }

    [Theory]
    [InlineData("12", 1_200L)]
    [InlineData("12.5", 1_250L)]
    [InlineData("0,05", 5L)]
    [InlineData("1.234", null)]
    [InlineData("-3", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Typed_money_is_read_exactly(string? text, long? expected) => Assert.Equal(expected, Money.Parse(text));

    private static async Task ChargeAsync(Till till, int cents)
    {
        foreach (var digit in cents.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            till.Type(digit - '0');
        }

        await till.PayAsync();
    }

    private async Task<Till> OpenAsync(TimeSpan undo = default)
    {
        var till = new Till(_vault, new PaymentClient(_api), TimeProvider.System, PaymentPolicy.Default) { Pace = (TimeSpan.Zero, undo) };
        await till.OpenAsync(isOnline: true, samples: []);
        return till;
    }

    private sealed class FakeVault : IDeviceVault, IDisposable
    {
        private readonly TestDevice _device = new();
        private readonly List<SealedPayment> _saved = [];

        public void Dispose() => _device.Dispose();

        public Task<string> GetPublicKeyAsync() => Task.FromResult(_device.PublicKey);

        public Task<SealedPayment> SealAsync(Sale sale, Role role)
        {
            var payment = new SealedPayment(role, _device.Sign(sale.Cents, sale.Method, sale.Offline));
            _saved.Add(payment);
            return Task.FromResult(payment);
        }

        public Task<IReadOnlyList<SealedPayment>> GetWaitingAsync() => Task.FromResult<IReadOnlyList<SealedPayment>>([.. _saved]);

        public Task ForgetAsync(int sequence)
        {
            _saved.RemoveAll(payment => payment.Payment.Request.Sequence == sequence);
            return Task.CompletedTask;
        }
    }

    /// <summary>The bank does the work, but the answer never comes back.</summary>
    private sealed class FlakyApi(ApiRouter router) : IPaymentApi
    {
        public int AnswersToLose { get; set; }

        public async Task<ApiResponse> SendAsync(ApiRequest request)
        {
            var answer = await router.SendAsync(request);
            return request.Method == "POST" && AnswersToLose-- > 0 ? new ApiResponse(503, "") : answer;
        }
    }
}
