using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Application;

public sealed record ApiRequest(string Method, string Path, string? Role, string? Body);

public sealed record ApiResponse(int Status, string Body);

/// <summary>
/// Answers HTTP requests without a server. The browser uses it. The same contract
/// tests run against this class and against the ASP.NET Core API.
/// </summary>
public sealed class ApiRouter(Bank bank)
{
    public async Task<ApiResponse> SendAsync(ApiRequest request)
    {
        var role = Enum.TryParse<Role>(request.Role, out var parsed) && Enum.IsDefined(parsed) ? parsed : (Role?)null;
        if (role is not { } actor)
        {
            return Fail(401, "Say who you are first.");
        }

        try
        {
            return (request.Method, request.Path.Trim('/').Split('/')) switch
            {
                ("POST", ["api", "devices"]) =>
                    Reply(await bank.RegisterAsync(Read(request, ApiJson.Default.RegisterDevice)), 201, ApiJson.Default.DeviceRegistered),
                ("POST", ["api", "devices", var device, "access"]) =>
                    Reply(await bank.ChangeAccessAsync(actor, device, Read(request, ApiJson.Default.ChangeAccess)), 200, ApiJson.Default.DeviceRegistered),
                ("GET", ["api", "payments"]) =>
                    Ok(200, await bank.ListAsync(), ApiJson.Default.IReadOnlyListPayment),
                ("POST", ["api", "payments"]) =>
                    ReplyPayment(await bank.SubmitAsync(actor, Read(request, ApiJson.Default.SubmitPayment))),
                ("POST", ["api", "payments", var number, "decision"]) when TryNumber(number, out var id) =>
                    Reply(await bank.DecideAsync(actor, id, Read(request, ApiJson.Default.DecidePayment)), 200, ApiJson.Default.Payment),
                ("POST", ["api", "payments", var number, "refunds"]) when TryNumber(number, out var id) =>
                    Reply(await bank.RefundAsync(actor, id, Read(request, ApiJson.Default.RefundPayment)), 200, ApiJson.Default.Payment),
                ("POST", ["api", "closings"]) =>
                    Reply(await bank.CloseDayAsync(actor, Read(request, ApiJson.Default.CloseDay)), 201, ApiJson.Default.DayClosed),
                ("GET", ["api", "audit"]) =>
                    Reply(await bank.AuditAsync(actor), 200, ApiJson.Default.AuditReport),
                _ => Fail(404, "That address does not exist."),
            };
        }
        catch (JsonException)
        {
            return Fail(400, "The request is not complete.");
        }
    }

    public static int StatusOf(ProblemKind kind) => kind switch
    {
        ProblemKind.Forged => 401,
        ProblemKind.Forbidden => 403,
        ProblemKind.NotFound => 404,
        ProblemKind.Conflict => 409,
        _ => 422,
    };

    /// <summary>A payment in review was received but not charged yet, so it is not "created".</summary>
    public static int StatusOf(Payment payment) => payment.Status switch
    {
        PaymentStatus.InReview => 202,
        PaymentStatus.Declined => 422,
        _ => 201,
    };

    private static ApiResponse ReplyPayment(Outcome<Payment> outcome) =>
        Reply(outcome, outcome.Value is { } payment ? StatusOf(payment) : 0, ApiJson.Default.Payment);

    private static ApiResponse Reply<T>(Outcome<T> outcome, int status, JsonTypeInfo<T> type)
        where T : class => outcome.Value is { } value
            ? Ok(status, value, type)
            : Fail(StatusOf(outcome.Problem!.Kind), outcome.Problem.Message);

    private static ApiResponse Ok<T>(int status, T value, JsonTypeInfo<T> type) =>
        new(status, JsonSerializer.Serialize(value, type));

    private static ApiResponse Fail(int status, string title) =>
        Ok(status, new ApiProblem(status, title), ApiJson.Default.ApiProblem);

    private static T Read<T>(ApiRequest request, JsonTypeInfo<T> type) =>
        JsonSerializer.Deserialize(request.Body ?? "", type) ?? throw new JsonException();

    private static bool TryNumber(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
}
