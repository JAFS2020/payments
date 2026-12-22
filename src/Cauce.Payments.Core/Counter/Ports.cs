using Cauce.Payments.Application;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Counter;

public sealed record Sale(long Cents, PaymentMethod Method, long AtMs, bool Offline);

/// <summary>A signed payment and who took it. It is kept until the bank answers.</summary>
public sealed record SealedPayment(Role Role, SubmitPayment Payment);

/// <summary>Signs payments and keeps them encrypted on the device.</summary>
public interface IDeviceVault
{
    Task<string> GetPublicKeyAsync();

    Task<SealedPayment> SealAsync(Sale sale, Role role);

    Task<IReadOnlyList<SealedPayment>> GetWaitingAsync();

    Task ForgetAsync(int sequence);
}

public interface IPaymentApi
{
    Task<ApiResponse> SendAsync(ApiRequest request);
}
