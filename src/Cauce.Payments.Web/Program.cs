using Cauce.Payments.Web;
using Cauce.Payments.Web.Browser;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.Services.AddSingleton<BrowserBridge>();
builder.Services.AddSingleton<Register>();

await builder.Build().RunAsync();
