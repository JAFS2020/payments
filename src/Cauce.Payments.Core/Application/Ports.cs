namespace Cauce.Payments.Application;

/// <summary>The server uses .NET cryptography and the browser uses its own. The rules do not notice.</summary>
public interface ISignatureVerifier
{
    Task<bool> IsValidAsync(string publicKey, string text, string signature);
}

public interface IBankStore
{
    Task<BankState> LoadAsync();

    Task SaveAsync(BankState state);
}

public sealed class MemoryBankStore : IBankStore
{
    private BankState _state = BankState.Empty;

    public Task<BankState> LoadAsync() => Task.FromResult(_state);

    public Task SaveAsync(BankState state)
    {
        _state = state;
        return Task.CompletedTask;
    }
}
