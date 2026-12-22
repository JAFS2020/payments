using System.Text.Json;
using Cauce.Payments.Application;
using Cauce.Payments.Counter;
using Microsoft.JSInterop;

namespace Cauce.Payments.Web.Browser;

/// <summary>Everything that only a browser can do, behind the ports of the core.</summary>
public sealed class BrowserBridge(IJSRuntime runtime) : ISignatureVerifier, IBankStore
{
    private readonly Lazy<Task<IJSObjectReference>> _module =
        new(() => runtime.InvokeAsync<IJSObjectReference>("import", "./js/browser.js").AsTask());

    public async Task<IDeviceVault> OpenVaultAsync() => new BrowserVault(await GetAsync<IJSObjectReference>("open"));

    public async Task<BrowserVault> OpenTrialVaultAsync() => new(await GetAsync<IJSObjectReference>("openTrialVault"));

    public Task<bool> IsValidAsync(string publicKey, string text, string signature) =>
        GetAsync<bool>("isValid", publicKey, text, signature);

    public async Task<BankState> LoadAsync()
    {
        var saved = await GetAsync<string?>("loadBank");
        return saved is null ? BankState.Empty : JsonSerializer.Deserialize(saved, ApiJson.Default.BankState) ?? BankState.Empty;
    }

    public Task SaveAsync(BankState state) => DoAsync("saveBank", JsonSerializer.Serialize(state, ApiJson.Default.BankState));

    public async Task<T> GetAsync<T>(string function, params object?[] values) =>
        await (await _module.Value).InvokeAsync<T>(function, values);

    public async Task DoAsync(string function, params object?[] values) =>
        await (await _module.Value).InvokeVoidAsync(function, values);
}

/// <summary>The keys stay in the browser. C# only sees signed payments.</summary>
public sealed class BrowserVault(IJSObjectReference vault) : IDeviceVault, IAsyncDisposable
{
    public ValueTask DisposeAsync() => vault.DisposeAsync();

    public Task<string> GetPublicKeyAsync() => vault.InvokeAsync<string>("getPublicKey").AsTask();

    public async Task<SealedPayment> SealAsync(Sale sale, Role role)
    {
        try
        {
            var body = JsonSerializer.Serialize(sale, ApiJson.Default.Sale);
            var saved = await vault.InvokeAsync<string>("seal", body, role.ToString());
            return JsonSerializer.Deserialize(saved, ApiJson.Default.SealedPayment)!;
        }
        catch (JSException exception)
        {
            throw new InvalidOperationException("The device could not save the payment.", exception);
        }
    }

    public async Task<IReadOnlyList<SealedPayment>> GetWaitingAsync() =>
        JsonSerializer.Deserialize(await vault.InvokeAsync<string>("getWaiting"), ApiJson.Default.IReadOnlyListSealedPayment)!;

    public Task ForgetAsync(int sequence) => vault.InvokeVoidAsync("forget", sequence).AsTask();

    public Task<string> StealAsync() => vault.InvokeAsync<string>("steal").AsTask();
}
