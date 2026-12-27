using Microsoft.JSInterop;
using Wasl.Application;

namespace Wasl.Client.Web;

/// <summary>Remet un fichier à l'utilisateur dans le navigateur : téléchargement, ou partage du système si l'appareil le permet.</summary>
internal sealed class BrowserFileSaver(IJSRuntime js) : IFileSaver, IAsyncDisposable
{
    internal const string ModulePath = "./_content/Wasl.Client.Web/js/wasl-files.js";

    private IJSObjectReference? _module;

    public async Task<bool> CanShareAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var module = await GetModuleAsync(cancellationToken);
            return await module.InvokeAsync<bool>("canShareFiles", cancellationToken);
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async Task<FileSaveResult> SaveAsync(TextFile file, CancellationToken cancellationToken = default)
    {
        var module = await GetModuleAsync(cancellationToken);
        await module.InvokeVoidAsync("download", cancellationToken, file.Name, file.MimeType, file.Content);
        return FileSaveResult.Saved;
    }

    public async Task<FileSaveResult> ShareAsync(TextFile file, CancellationToken cancellationToken = default)
    {
        var module = await GetModuleAsync(cancellationToken);
        string outcome;
        try
        {
            outcome = await module.InvokeAsync<string>("share", cancellationToken, file.Name, file.MimeType, file.Content);
        }
        catch (JSException)
        {
            outcome = "failed";
        }

        switch (outcome)
        {
            case "shared":
                return FileSaveResult.Shared;
            case "cancelled":
                return FileSaveResult.Cancelled;
            default:
                return await SaveAsync(file, cancellationToken);
        }
    }

    private async Task<IJSObjectReference> GetModuleAsync(CancellationToken cancellationToken) =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath);

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try
            {
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // Le navigateur est déjà fermé : rien à libérer.
            }
        }
    }
}
