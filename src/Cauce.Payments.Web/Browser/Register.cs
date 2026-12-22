using Cauce.Payments.Application;
using Cauce.Payments.Counter;
using Cauce.Payments.Domain;
using Microsoft.JSInterop;

namespace Cauce.Payments.Web.Browser;

public sealed record JsAnswer(int Status, string Body);

/// <summary>Connects the till, the simulated bank and the browser.</summary>
public sealed class Register : IPaymentApi, IDisposable
{
    private readonly BrowserBridge _browser;
    private readonly Bank _bank;
    private readonly ApiRouter _router;
    private readonly DotNetObjectReference<Register> _self;

    public Register(BrowserBridge browser)
    {
        _browser = browser;
        _bank = new Bank(browser, browser, TimeProvider.System, PaymentPolicy.Default);
        _router = new ApiRouter(_bank);
        _self = DotNetObjectReference.Create(this);
    }

    public event Action? Changed;

    public event Action<string>? KeyDown;

    public Till? Till { get; private set; }

    public bool IsOpenElsewhere { get; private set; }

    public bool HasUpdate { get; private set; }

    public bool IsBankUp { get; private set; } = true;

    /// <summary>The cash that is physically in the drawer.</summary>
    public CashDrawer Drawer { get; } = new();

    public async Task OpenAsync()
    {
        if (!await _browser.GetAsync<bool>("takeRegister", _self, false))
        {
            RegisterTaken();
            return;
        }

        await _browser.DoAsync("answerRequests", _self);
        var till = new Till(await _browser.OpenVaultAsync(), new PaymentClient(this), TimeProvider.System, PaymentPolicy.Default);
        var scenario = await _browser.GetAsync<string?>("getScenario");
        var isOnline = scenario != "offline" && await _browser.GetAsync<bool>("isOnline");
        await till.OpenAsync(isOnline, SampleDay.Create(TimeProvider.System));
        IsBankUp = scenario != "outage";
        Drawer.Fill((await _browser.LoadAsync()).DrawerCents);
        Till = till;
        Changed?.Invoke();
        await _browser.DoAsync("start", _self);
    }

    public Task UseHereAsync() => _browser.DoAsync("useHere", _self);

    public Task StartOverAsync() => _browser.DoAsync("startOver");

    public Task UpdateAsync() => _browser.DoAsync("update");

    public void SwitchBank(bool isUp)
    {
        IsBankUp = isUp;
        Changed?.Invoke();
    }

    public async Task RefreshDrawerAsync() => Drawer.Fill((await _browser.LoadAsync()).DrawerCents);

    public async Task<ApiResponse> SendAsync(ApiRequest request)
    {
        var answer = await _browser.GetAsync<JsAnswer>("send", _self, request.Method, request.Path, request.Role, request.Body);
        return new ApiResponse(answer.Status, answer.Body);
    }

    [JSInvokable]
    public async Task<JsAnswer> Answer(string method, string path, string? role, string? body)
    {
        if (!IsBankUp)
        {
            return new JsAnswer(503, """{"status":503,"title":"The bank is not answering."}""");
        }

        var response = await _router.SendAsync(new ApiRequest(method, path, role, body));
        return new JsAnswer(response.Status, response.Body);
    }

    [JSInvokable]
    public Task ConnectionChanged(bool isOnline) => Till?.ConnectAsync(isOnline) ?? Task.CompletedTask;

    [JSInvokable]
    public void KeyPressed(string key) => KeyDown?.Invoke(key);

    [JSInvokable]
    public void RegisterTaken()
    {
        IsOpenElsewhere = true;
        Changed?.Invoke();
    }

    [JSInvokable]
    public void UpdateReady()
    {
        HasUpdate = true;
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _self.Dispose();
        _bank.Dispose();
    }
}
