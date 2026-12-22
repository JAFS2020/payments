using System.Threading.RateLimiting;
using Cauce.Payments.Api;
using Cauce.Payments.Application;
using Cauce.Payments.Domain;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(server =>
{
    server.AddServerHeader = false;
    server.Limits.MaxRequestBodySize = 16 * 1024;
});
builder.Services.ConfigureHttpJsonOptions(json =>
{
    json.SerializerOptions.TypeInfoResolverChain.Insert(0, ApiJson.Default);
    json.SerializerOptions.RespectNullableAnnotations = true;
    json.SerializerOptions.RespectRequiredConstructorParameters = true;
});
builder.Services.Configure<RouteHandlerOptions>(routes => routes.ThrowOnBadRequest = false);
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info = new() { Title = "Cauce Payments", Version = "1.0", Description = $"Every request says its role in the {RoleFilter.Header} header: Cashier, Supervisor or Auditor." };
    document.Servers = null;
    return Task.CompletedTask;
}));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(PaymentPolicy.Default);
builder.Services.AddSingleton<IBankStore, MemoryBankStore>();
builder.Services.AddSingleton<ISignatureVerifier, EcdsaVerifier>();
builder.Services.AddSingleton<Bank>();
builder.Services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 300, Window = TimeSpan.FromMinutes(1) }));
});

// The role comes from a header so anyone can try every role. That is not a login,
// so the API refuses to start this way outside development and tests.
if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("Connect a real identity provider before running outside development.");
}

var app = builder.Build();
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
    await next(context);
});
app.UseRateLimiter();
app.MapPayments();
app.MapOpenApi();
app.Run();

public partial class Program;
