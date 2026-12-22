using Cauce.Payments.Application;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Api;

internal static class PaymentEndpoints
{
    public static void MapPayments(this WebApplication app)
    {
        var api = app.MapGroup("/api").AddEndpointFilter<RoleFilter>();

        api.MapPost("/devices", async (RegisterDevice command, Bank bank) =>
            Reply(await bank.RegisterAsync(command), StatusCodes.Status201Created))
            .WithSummary("Registers the public key of a device")
            .Produces<DeviceRegistered>(StatusCodes.Status201Created)
            .Fails(StatusCodes.Status422UnprocessableEntity);

        api.MapPost("/devices/{device}/access", async (string device, ChangeAccess command, Bank bank, HttpContext context) =>
            Reply(await bank.ChangeAccessAsync(RoleFilter.RoleOf(context), device, command), StatusCodes.Status200OK))
            .WithSummary("Blocks or unblocks a device")
            .Produces<DeviceRegistered>()
            .Fails(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        api.MapGet("/payments", async (Bank bank) => Results.Json(await bank.ListAsync(), ApiJson.Default.IReadOnlyListPayment))
            .WithSummary("Lists the payments, newest first")
            .Produces<IReadOnlyList<Payment>>()
            .Fails();

        api.MapPost("/payments", async (SubmitPayment command, Bank bank, HttpContext context) =>
        {
            var outcome = await bank.SubmitAsync(RoleFilter.RoleOf(context), command);
            return Reply(outcome, outcome.Value is { } payment ? ApiRouter.StatusOf(payment) : 0);
        })
            .WithSummary("Charges a signed payment, once")
            .WithDescription("201 paid, 202 on hold for a person, 422 declined. 409 means that it was already charged or that one before it is missing.")
            .Produces<Payment>(StatusCodes.Status201Created)
            .Produces<Payment>(StatusCodes.Status202Accepted)
            .Fails(StatusCodes.Status403Forbidden, StatusCodes.Status409Conflict, StatusCodes.Status422UnprocessableEntity);

        api.MapPost("/payments/{number:int}/decision", async (int number, DecidePayment command, Bank bank, HttpContext context) =>
            Reply(await bank.DecideAsync(RoleFilter.RoleOf(context), number, command), StatusCodes.Status200OK))
            .WithSummary("Approves or declines a payment on hold")
            .Produces<Payment>()
            .Fails(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        api.MapPost("/payments/{number:int}/refunds", async (int number, RefundPayment command, Bank bank, HttpContext context) =>
            Reply(await bank.RefundAsync(RoleFilter.RoleOf(context), number, command), StatusCodes.Status200OK))
            .WithSummary("Returns all or part of a payment, once for each key")
            .Produces<Payment>()
            .Fails(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status422UnprocessableEntity);

        api.MapPost("/closings", async (CloseDay command, Bank bank, HttpContext context) =>
            Reply(await bank.CloseDayAsync(RoleFilter.RoleOf(context), command), StatusCodes.Status201Created))
            .WithSummary("Closes the day and compares the cash")
            .Produces<DayClosed>(StatusCodes.Status201Created)
            .Fails(StatusCodes.Status403Forbidden, StatusCodes.Status409Conflict, StatusCodes.Status422UnprocessableEntity);

        api.MapGet("/audit", async (Bank bank, HttpContext context) =>
            Reply(await bank.AuditAsync(RoleFilter.RoleOf(context)), StatusCodes.Status200OK))
            .WithSummary("Reads the log and says where it was changed, if it was")
            .Produces<AuditReport>()
            .Fails(StatusCodes.Status403Forbidden);
    }

    private static void Fails(this RouteHandlerBuilder endpoint, params int[] codes)
    {
        foreach (var code in codes.Prepend(StatusCodes.Status401Unauthorized))
        {
            endpoint.Produces<ApiProblem>(code);
        }
    }

    private static IResult Reply<T>(Outcome<T> outcome, int status)
        where T : class
    {
        if (outcome.Problem is not { } problem)
        {
            return Results.Json(outcome.Value, ApiJson.Default, statusCode: status);
        }

        var code = ApiRouter.StatusOf(problem.Kind);
        return Results.Json(new ApiProblem(code, problem.Message), ApiJson.Default.ApiProblem, statusCode: code);
    }
}

/// <summary>Stops requests without a known role before they reach a use case.</summary>
internal sealed class RoleFilter : IEndpointFilter
{
    public const string Header = "X-Demo-Role";

    public static Role RoleOf(HttpContext context) => (Role)context.Items[Header]!;

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (!Enum.TryParse<Role>(context.HttpContext.Request.Headers[Header], out var role) || !Enum.IsDefined(role))
        {
            const int code = StatusCodes.Status401Unauthorized;
            return ValueTask.FromResult<object?>(
                Results.Json(new ApiProblem(code, "Say who you are first."), ApiJson.Default.ApiProblem, statusCode: code));
        }

        context.HttpContext.Items[Header] = role;
        return next(context);
    }
}
