using Microsoft.JSInterop;
using Wasl.Application;

namespace Wasl.Client.Web;

/// <summary>
/// Mises à jour de la PWA : le module JavaScript surveille le service worker et appelle <see cref="OnUpdateReady"/> quand
/// une nouvelle version attend. L'activation (message <c>SKIP_WAITING</c>) n'a lieu que dans <see cref="ApplyAsync"/>.
/// </summary>
public sealed class BrowserUpdateNotifier(IJSRuntime js) : IUpdateNotifier, IAsyncDisposable
{
    internal const string ModulePath = "./_content/Wasl.Client.Web/js/wasl-updates.js";

    private IJSObjectReference? _module;
    private DotNetObjectReference<BrowserUpdateNotifier>? _self;
    private bool _started;

    public bool IsUpdateReady { get; private set; }

    public event Action? UpdateReady;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath);
            _self = DotNetObjectReference.Create(this);
            await _module.InvokeAsync<bool>("watch", cancellationToken, _self);
        }
        catch (JSException)
        {
            // Pas de service worker (navigateur ancien, mode privé) : l'application fonctionne, sans avertissement de mise à jour.
            _started = false;
        }
    }

    /// <summary>Appelé par le module JavaScript.</summary>
    [JSInvokable]
    public void OnUpdateReady()
    {
        if (IsUpdateReady)
        {
            return;
        }

        IsUpdateReady = true;
        UpdateReady?.Invoke();
    }

    public async Task<bool> ApplyAsync(CancellationToken cancellationToken = default)
    {
        if (_module is null || !IsUpdateReady)
        {
            return false;
        }

        try
        {
            return await _module.InvokeAsync<bool>("apply", cancellationToken);
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _self?.Dispose();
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
