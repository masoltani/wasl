using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Wasl.Application;
using Wasl.Client.Core;
using Wasl.Client.Web;
using Wasl.Domain;
using Wasl.UI;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services
    .AddWaslApplication()
    .AddWaslClientCore()
    .AddWaslBrowserStorage()
    .AddDocumentRepository<Receipt>("receipts")
    .AddDocumentRepository<AppSettings>("settings")
    .AddDocumentRepository<PendingScan>("pendingScans")
    .AddDocumentRepository<Product>("products")
    .AddWaslUi();

await builder.Build().RunAsync();
