using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cauce.Payments.Application;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Tests;

/// <summary>
/// The promise of the API. It runs twice: against the router that lives in the
/// browser and against the ASP.NET Core server. If one drifts, a test fails.
/// </summary>
public abstract class PaymentContract : IDisposable
{
    private readonly TestDevice _device = new();

    protected abstract Task<ApiResponse> SendAsync(ApiRequest request);

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing) => _device.Dispose();

    [Fact]
    public async Task A_payment_is_charged_once_even_if_it_is_sent_twice()
    {
        await RegisterAsync();
        var payment = _device.Sign(12_000);

        Assert.Equal(201, (await PayAsync(payment)).Status);
        Assert.Equal(409, (await PayAsync(payment)).Status);
        Assert.Single(await ListAsync());
    }

    [Fact]
    public async Task The_same_payment_sent_at_the_same_time_is_charged_once()
    {
        await RegisterAsync();
        var payment = _device.Sign(12_000);

        var answers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => PayAsync(payment)));

        Assert.Single(answers, answer => answer.Status == 201);
        Assert.Single(await ListAsync());
    }

    [Fact]
    public async Task A_changed_amount_is_rejected_and_written_down()
    {
        await RegisterAsync();
        var payment = _device.Sign(12_000);

        var answer = await PayAsync(payment with { Request = payment.Request with { Cents = 100 } });

        Assert.Equal(401, answer.Status);
        Assert.Empty(await ListAsync());
        Assert.Contains((await AuditAsync()).Entries, entry => entry.Action == "Rejected");
    }

    [Fact]
    public async Task A_payment_from_an_unknown_device_is_rejected() =>
        Assert.Equal(401, (await PayAsync(_device.Sign(12_000))).Status);

    [Fact]
    public async Task A_hidden_payment_is_noticed()
    {
        await RegisterAsync();
        _device.Sign(5_000);

        Assert.Equal(409, (await PayAsync(_device.Sign(6_000))).Status);
    }

    [Theory]
    [InlineData(500_001, PaymentMethod.Card, false, 422)]
    [InlineData(500_000, PaymentMethod.Card, false, 202)]
    [InlineData(300_000, PaymentMethod.Card, false, 201)]
    [InlineData(500_000, PaymentMethod.Cash, false, 201)]
    [InlineData(50_001, PaymentMethod.Card, true, 422)]
    [InlineData(50_000, PaymentMethod.Card, true, 201)]
    [InlineData(400_000, PaymentMethod.Cash, true, 201)]
    [InlineData(0, PaymentMethod.Card, false, 422)]
    [InlineData(-100, PaymentMethod.Cash, false, 422)]
    public async Task Limits_answer_with_the_right_code(long cents, PaymentMethod method, bool offline, int expected)
    {
        await RegisterAsync();
        Assert.Equal(expected, (await PayAsync(_device.Sign(cents, method, offline))).Status);
    }

    [Fact]
    public async Task A_declined_payment_does_not_block_the_next_one()
    {
        await RegisterAsync();
        Assert.Equal(422, (await PayAsync(_device.Sign(900_000))).Status);
        Assert.Equal(201, (await PayAsync(_device.Sign(1_000))).Status);
    }

    [Fact]
    public async Task Only_a_supervisor_can_return_money()
    {
        await RegisterAsync();
        await PayAsync(_device.Sign(10_000));

        Assert.Equal(403, (await RefundAsync(Role.Cashier, 1, "a", 1_000)).Status);
        Assert.Equal(403, (await RefundAsync(Role.Auditor, 1, "a", 1_000)).Status);
        Assert.Equal(200, (await RefundAsync(Role.Supervisor, 1, "a", 1_000)).Status);
        Assert.Contains((await AuditAsync()).Entries, entry => entry is { Action: "Denied", Actor: "Cashier" });
    }

    [Fact]
    public async Task Nobody_gets_back_more_than_they_paid()
    {
        await RegisterAsync();
        await PayAsync(_device.Sign(10_000));

        Assert.Equal(200, (await RefundAsync(Role.Supervisor, 1, "a", 4_000)).Status);
        Assert.Equal(409, (await RefundAsync(Role.Supervisor, 1, "a", 4_000)).Status);
        Assert.Equal(422, (await RefundAsync(Role.Supervisor, 1, "b", 6_001)).Status);
        Assert.Equal(200, (await RefundAsync(Role.Supervisor, 1, "c", 6_000)).Status);
        Assert.Equal(422, (await RefundAsync(Role.Supervisor, 1, "d", 1)).Status);
        Assert.Equal(PaymentStatus.Refunded, (await ListAsync())[0].Status);
    }

    [Fact]
    public async Task A_refund_of_a_missing_payment_is_not_found() =>
        Assert.Equal(404, (await RefundAsync(Role.Supervisor, 7, "a", 1)).Status);

    [Fact]
    public async Task A_doubtful_payment_waits_for_a_person()
    {
        await RegisterAsync();
        await PayAsync(_device.Sign(400_000));
        var decision = Json(new DecidePayment(true), ApiJson.Default.DecidePayment);

        Assert.Equal(409, (await CloseAsync(Role.Supervisor, 0)).Status);
        Assert.Equal(403, (await SendAsync(new("POST", "/api/payments/1/decision", "Cashier", decision))).Status);
        Assert.Equal(200, (await SendAsync(new("POST", "/api/payments/1/decision", "Supervisor", decision))).Status);
        Assert.Equal(409, (await SendAsync(new("POST", "/api/payments/1/decision", "Supervisor", decision))).Status);
        Assert.Equal(PaymentStatus.Paid, (await ListAsync())[0].Status);
    }

    [Fact]
    public async Task The_day_closes_with_the_cash_that_should_be_there()
    {
        await RegisterAsync();
        await PayAsync(_device.Sign(10_000, PaymentMethod.Cash));
        await PayAsync(_device.Sign(7_000));
        await RefundAsync(Role.Supervisor, 1, "a", 2_500);

        Assert.Equal(403, (await CloseAsync(Role.Cashier, 7_500)).Status);
        var answer = await CloseAsync(Role.Supervisor, 7_000);

        Assert.Equal(201, answer.Status);
        var closed = JsonSerializer.Deserialize(answer.Body, ApiJson.Default.DayClosed)!;
        Assert.Equal(7_500, closed.ExpectedCents);
        Assert.Equal(-500, closed.DifferenceCents);
    }

    [Fact]
    public async Task A_stolen_device_stops_charging_until_it_is_unblocked()
    {
        await RegisterAsync();
        var payment = _device.Sign(1_000);

        Assert.Equal(403, (await AccessAsync(Role.Cashier, false)).Status);
        Assert.Equal(200, (await AccessAsync(Role.Supervisor, false)).Status);
        Assert.Equal(403, (await PayAsync(payment)).Status);
        Assert.Equal(200, (await AccessAsync(Role.Supervisor, true)).Status);
        Assert.Equal(201, (await PayAsync(payment)).Status);
    }

    [Fact]
    public async Task An_auditor_can_look_but_not_touch()
    {
        await RegisterAsync();
        Assert.Equal(403, (await PayAsync(_device.Sign(1_000), "Auditor")).Status);
        Assert.Equal(403, (await SendAsync(new("GET", "/api/audit", "Cashier", null))).Status);
        Assert.Null((await AuditAsync()).BrokenAt);
    }

    [Theory]
    [InlineData("GET", "/api/payments", null, null, 401)]
    [InlineData("GET", "/api/payments", "Owner", null, 401)]
    [InlineData("GET", "/api/payments", "7", null, 401)]
    [InlineData("GET", "/api/nothing", "Cashier", null, 404)]
    [InlineData("POST", "/api/payments", "Cashier", "{}", 400)]
    [InlineData("POST", "/api/payments", "Cashier", "not json", 400)]
    [InlineData("POST", "/api/payments", "Cashier", "{\"device\":null,\"request\":null,\"signature\":null}", 400)]
    public async Task Bad_requests_never_break_the_system(string method, string path, string? role, string? body, int expected) =>
        Assert.Equal(expected, (await SendAsync(new(method, path, role, body))).Status);

    private static string Json<T>(T value, JsonTypeInfo<T> type) => JsonSerializer.Serialize(value, type);

    private async Task RegisterAsync()
    {
        var body = Json(new RegisterDevice(_device.PublicKey), ApiJson.Default.RegisterDevice);
        Assert.Equal(201, (await SendAsync(new("POST", "/api/devices", "Cashier", body))).Status);
    }

    private Task<ApiResponse> PayAsync(SubmitPayment payment, string role = "Cashier") =>
        SendAsync(new("POST", "/api/payments", role, Json(payment, ApiJson.Default.SubmitPayment)));

    private Task<ApiResponse> RefundAsync(Role role, int number, string key, long cents) =>
        SendAsync(new("POST", $"/api/payments/{number}/refunds", role.ToString(), Json(new RefundPayment(key, cents), ApiJson.Default.RefundPayment)));

    private Task<ApiResponse> AccessAsync(Role role, bool allowed) =>
        SendAsync(new("POST", $"/api/devices/{_device.Id}/access", role.ToString(), Json(new ChangeAccess(allowed), ApiJson.Default.ChangeAccess)));

    private Task<ApiResponse> CloseAsync(Role role, long counted) =>
        SendAsync(new("POST", "/api/closings", role.ToString(), Json(new CloseDay(counted), ApiJson.Default.CloseDay)));

    private async Task<IReadOnlyList<Payment>> ListAsync() =>
        JsonSerializer.Deserialize((await SendAsync(new("GET", "/api/payments", "Cashier", null))).Body, ApiJson.Default.IReadOnlyListPayment)!;

    private async Task<AuditReport> AuditAsync() =>
        JsonSerializer.Deserialize((await SendAsync(new("GET", "/api/audit", "Auditor", null))).Body, ApiJson.Default.AuditReport)!;
}
