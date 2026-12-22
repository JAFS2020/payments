using Cauce.Payments.Application;
using Cauce.Payments.Counter;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Web.Browser;

public sealed record Verdict(string Title, string Text, string Proof);

/// <summary>Attacks against a second device and a second bank, with the same code as the real ones.</summary>
public sealed class Trial(BrowserBridge browser) : IDisposable
{
    private const long Cents = 12_000;
    private readonly Bank _bank = new(new MemoryBankStore(), browser, TimeProvider.System, PaymentPolicy.Default);
    private BrowserVault _vault = null!;

    public static async Task<Verdict> RunAsync(BrowserBridge browser, Func<Trial, Task<Verdict>> attack)
    {
        using var trial = new Trial(browser);
        await using var vault = await browser.OpenTrialVaultAsync();
        trial._vault = vault;
        await trial.Client.RegisterAsync(await trial._vault.GetPublicKeyAsync());
        return await attack(trial);
    }

    private PaymentClient Client => new(new DirectApi(new ApiRouter(_bank)));

    public void Dispose() => _bank.Dispose();

    public async Task<Verdict> ReadAsync()
    {
        await SellAsync();
        return new(
            "All you get is noise.",
            "The payment is encrypted with AES-256-GCM. This page can use the key, but nobody can copy it.",
            $"{(await _vault.StealAsync())[..200]}...");
    }

    public async Task<Verdict> ChangeAmountAsync()
    {
        var sale = await SellAsync();
        var changed = sale with { Payment = sale.Payment with { Request = sale.Payment.Request with { Cents = 100 } } };
        var answer = await Client.SubmitAsync(changed);
        return new("Rejected. The signature does not match.", "The device signed 120.00. You sent 1.00, so the bank refuses it.", $"POST /payments {answer.Status}");
    }

    public async Task<Verdict> SendTwiceAsync()
    {
        var sale = await SellAsync();
        var (first, second) = (await Client.SubmitAsync(sale), await Client.SubmitAsync(sale));
        return new("Charged once.", "The copy is perfect, but each payment has its own key and the bank already used this one.", $"First {first.Status}, second {second.Status}");
    }

    public async Task<Verdict> HideAsync()
    {
        await SellAsync();
        var answer = await Client.SubmitAsync(await SellAsync());
        return new("Caught. One is missing.", "Each payment carries the fingerprint of the one before. Take one out and the next does not fit.", $"Expected number 1, got number 2: {answer.Status}");
    }

    private Task<SealedPayment> SellAsync() =>
        _vault.SealAsync(new Sale(Cents, PaymentMethod.Card, TimeProvider.System.GetUtcNow().ToUnixTimeMilliseconds(), Offline: false), Role.Cashier);

    private sealed class DirectApi(ApiRouter router) : IPaymentApi
    {
        public Task<ApiResponse> SendAsync(ApiRequest request) => router.SendAsync(request);
    }
}
