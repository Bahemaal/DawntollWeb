using Dawntoll.Core.Multiplayer;
using Dawntoll.Web;
using Dawntoll.Web.Browser;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
builder.Services.AddScoped<BrowserBridge>();
builder.Services.AddScoped(provider => new CrewLobby(() => new BrowserPeerTransport(provider.GetRequiredService<BrowserBridge>())));
await builder.Build().RunAsync();
