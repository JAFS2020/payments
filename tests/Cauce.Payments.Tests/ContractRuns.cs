using System.Text;
using Cauce.Payments.Api;
using Cauce.Payments.Application;
using Cauce.Payments.Domain;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Cauce.Payments.Tests;

public sealed class BrowserRouterTests : PaymentContract
{
    private readonly Bank _bank = new(new MemoryBankStore(), new EcdsaVerifier(), TimeProvider.System, PaymentPolicy.Default);

    protected override Task<ApiResponse> SendAsync(ApiRequest request) => new ApiRouter(_bank).SendAsync(request);

    protected override void Dispose(bool disposing)
    {
        _bank.Dispose();
        base.Dispose(disposing);
    }
}

public sealed class ServerApiTests : PaymentContract
{
    private readonly WebApplicationFactory<Program> _server = new();

    [Fact]
    public async Task The_server_hides_its_name_and_blocks_guessing_of_content()
    {
        using var client = _server.CreateClient();
        using var answer = await client.GetAsync(new Uri("/api/payments", UriKind.Relative));

        Assert.False(answer.Headers.Contains("Server"));
        Assert.Equal("nosniff", Assert.Single(answer.Headers.GetValues("X-Content-Type-Options")));
    }

    /// <summary>To accept a change: UPDATE_DOCS=1 dotnet test</summary>
    [Fact]
    public async Task The_published_contract_matches_the_code()
    {
        var file = Path.Combine(RepositoryFiles.Root, "docs", "api", "openapi.json");
        using var client = _server.CreateClient();
        var current = (await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative))).ReplaceLineEndings("\n") + "\n";
        if (Environment.GetEnvironmentVariable("UPDATE_DOCS") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, current);
        }

        Assert.Equal((await File.ReadAllTextAsync(file)).ReplaceLineEndings("\n"), current);
    }

    [Fact]
    public void The_demo_login_cannot_reach_production()
    {
        using var production = _server.WithWebHostBuilder(host => host.UseSetting("environment", "Production"));
        Assert.Throws<InvalidOperationException>(() => production.CreateClient());
    }

    [Fact]
    public async Task Too_many_requests_are_slowed_down()
    {
        using var client = _server.CreateClient();
        var codes = new List<int>();
        for (var i = 0; i < 301; i++)
        {
            using var answer = await client.GetAsync(new Uri("/api/payments", UriKind.Relative));
            codes.Add((int)answer.StatusCode);
        }

        Assert.Equal(429, codes[^1]);
    }

    protected override async Task<ApiResponse> SendAsync(ApiRequest request)
    {
        using var client = _server.CreateClient();
        using var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Path);
        if (request.Role is not null)
        {
            message.Headers.Add("X-Demo-Role", request.Role);
        }

        if (request.Body is not null)
        {
            message.Content = new StringContent(request.Body, Encoding.UTF8, "application/json");
        }

        using var answer = await client.SendAsync(message);
        return new ApiResponse((int)answer.StatusCode, await answer.Content.ReadAsStringAsync());
    }

    protected override void Dispose(bool disposing)
    {
        _server.Dispose();
        base.Dispose(disposing);
    }
}
