using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cauce.Payments.Application;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Counter;

/// <summary>What the bank said, or why it did not.</summary>
public sealed record Answer<T>(int Status, T? Value, string? Problem)
    where T : class
{
    /// <summary>Nobody knows if the request arrived, so it must be sent again.</summary>
    public bool IsLost => Status is 0 or 429 or >= 500;
}

/// <summary>Typed access to the API, so the screens never touch JSON or addresses.</summary>
public sealed class PaymentClient(IPaymentApi api)
{
    public event Action<string, string, int>? Answered;

    public Task<Answer<DeviceRegistered>> RegisterAsync(string publicKey) =>
        PostAsync("/devices", Role.Cashier, new RegisterDevice(publicKey), ApiJson.Default.RegisterDevice, ApiJson.Default.DeviceRegistered);

    public Task<Answer<DeviceRegistered>> ChangeAccessAsync(Role role, string device, bool allowed) =>
        PostAsync($"/devices/{device}/access", role, new ChangeAccess(allowed), ApiJson.Default.ChangeAccess, ApiJson.Default.DeviceRegistered);

    public Task<Answer<Payment>> SubmitAsync(SealedPayment payment) =>
        PostAsync("/payments", payment.Role, payment.Payment, ApiJson.Default.SubmitPayment, ApiJson.Default.Payment);

    public Task<Answer<Payment>> RefundAsync(Role role, int number, RefundPayment command) =>
        PostAsync($"/payments/{number}/refunds", role, command, ApiJson.Default.RefundPayment, ApiJson.Default.Payment);

    public Task<Answer<Payment>> DecideAsync(Role role, int number, bool approve) =>
        PostAsync($"/payments/{number}/decision", role, new DecidePayment(approve), ApiJson.Default.DecidePayment, ApiJson.Default.Payment);

    public Task<Answer<DayClosed>> CloseDayAsync(Role role, long countedCents) =>
        PostAsync("/closings", role, new CloseDay(countedCents), ApiJson.Default.CloseDay, ApiJson.Default.DayClosed);

    public Task<Answer<IReadOnlyList<Payment>>> ListAsync(Role role) =>
        SendAsync(new ApiRequest("GET", "/api/payments", role.ToString(), null), ApiJson.Default.IReadOnlyListPayment);

    public Task<Answer<AuditReport>> AuditAsync(Role role) =>
        SendAsync(new ApiRequest("GET", "/api/audit", role.ToString(), null), ApiJson.Default.AuditReport);

    private Task<Answer<TAnswer>> PostAsync<TBody, TAnswer>(
        string path, Role role, TBody body, JsonTypeInfo<TBody> bodyType, JsonTypeInfo<TAnswer> answerType)
        where TAnswer : class =>
        SendAsync(new ApiRequest("POST", $"/api{path}", role.ToString(), JsonSerializer.Serialize(body, bodyType)), answerType);

    private async Task<Answer<T>> SendAsync<T>(ApiRequest request, JsonTypeInfo<T> type)
        where T : class
    {
        var response = await api.SendAsync(request);
        Answered?.Invoke(request.Method, request.Path["/api".Length..], response.Status);
        return Read(response, type);
    }

    private static Answer<T> Read<T>(ApiResponse response, JsonTypeInfo<T> type)
        where T : class
    {
        try
        {
            // A declined payment answers 422 and still carries the payment.
            using var body = JsonDocument.Parse(response.Body);
            return body.RootElement.TryGetPropertyOf("title", out var title)
                ? new Answer<T>(response.Status, null, title)
                : new Answer<T>(response.Status, body.RootElement.Deserialize(type), null);
        }
        catch (JsonException)
        {
            return new Answer<T>(response.Status is >= 400 ? response.Status : 0, null, "The answer could not be read.");
        }
    }
}

internal static class JsonElementReading
{
    public static bool TryGetPropertyOf(this JsonElement element, string name, out string? text)
    {
        text = null;
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return false;
        }

        text = value.GetString();
        return true;
    }
}
