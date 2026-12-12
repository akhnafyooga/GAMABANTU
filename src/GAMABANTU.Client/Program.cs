using GAMABANTU.Client;
using GAMABANTU.Client.Services;
using GAMABANTU.Client.Services.Local;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

// Local sandbox backend behind the service contracts. Swap these registrations for HTTP
// implementations when the API is ready; pages depend only on the interfaces.
builder.Services.AddSingleton<LocalBackend>();
builder.Services.AddSingleton<IAppEvents>(sp => sp.GetRequiredService<LocalBackend>());
builder.Services.AddSingleton<IAccountService>(sp => sp.GetRequiredService<LocalBackend>());
builder.Services.AddSingleton<IMarketplaceService>(sp => sp.GetRequiredService<LocalBackend>());
builder.Services.AddSingleton<IChatService>(sp => sp.GetRequiredService<LocalBackend>());
builder.Services.AddSingleton<IPaymentService>(sp => sp.GetRequiredService<LocalBackend>());
builder.Services.AddSingleton<INotificationService>(sp => sp.GetRequiredService<LocalBackend>());
builder.Services.AddSingleton<IEarningsService>(sp => sp.GetRequiredService<LocalBackend>());
builder.Services.AddSingleton<ISandbox>(sp => sp.GetRequiredService<LocalBackend>());
builder.Services.AddScoped<LocationService>();
builder.Services.AddSingleton<ToastService>();
builder.Services.AddSingleton<AppModeService>();

var host = builder.Build();
await host.Services.GetRequiredService<LocalBackend>().LoadAsync();
await host.RunAsync();
