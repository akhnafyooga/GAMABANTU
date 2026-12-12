using GAMABANTU.Client;
using GAMABANTU.Client.Services;
using GAMABANTU.Client.Services.Http;
using GAMABANTU.Client.Services.Local;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddSingleton(new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

// Pages know only the interfaces. The website's own dev server (port 5062) runs the demo without a server, for design work.
// Everywhere else, also locally through the API's address, the data comes from the API.
var address = new Uri(builder.HostEnvironment.BaseAddress);
if (builder.HostEnvironment.IsDevelopment() && address.Port == 5062) AddBackend<LocalBackend>();
else AddBackend<HttpBackend>();
builder.Services.AddScoped<LocationService>();
builder.Services.AddSingleton<ToastService>();
builder.Services.AddSingleton<AppModeService>();

var host = builder.Build();
// Data first, so the first page shows everything at once.
if (host.Services.GetService<LocalBackend>() is { } local) await local.LoadAsync();
else await host.Services.GetRequiredService<HttpBackend>().StartAsync();
await host.RunAsync();

void AddBackend<T>() where T : class, IAppEvents, IConnection, IAccountService, IMarketplaceService, IChatService, IPaymentService, INotificationService, IEarningsService, ISupportService, ISandbox
{
    builder.Services.AddSingleton<T>();
    builder.Services.AddSingleton<IAppEvents>(sp => sp.GetRequiredService<T>());
    builder.Services.AddSingleton<IConnection>(sp => sp.GetRequiredService<T>());
    builder.Services.AddSingleton<IAccountService>(sp => sp.GetRequiredService<T>());
    builder.Services.AddSingleton<IMarketplaceService>(sp => sp.GetRequiredService<T>());
    builder.Services.AddSingleton<IChatService>(sp => sp.GetRequiredService<T>());
    builder.Services.AddSingleton<IPaymentService>(sp => sp.GetRequiredService<T>());
    builder.Services.AddSingleton<INotificationService>(sp => sp.GetRequiredService<T>());
    builder.Services.AddSingleton<IEarningsService>(sp => sp.GetRequiredService<T>());
    builder.Services.AddSingleton<ISupportService>(sp => sp.GetRequiredService<T>());
    builder.Services.AddSingleton<ISandbox>(sp => sp.GetRequiredService<T>());
}
