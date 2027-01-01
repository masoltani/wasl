using Microsoft.JSInterop;
using Wasl.Application;

namespace Wasl.Client.Web;

/// <summary>État du réseau d'après le navigateur (<c>navigator.onLine</c> et événements « online » / « offline »).</summary>
public sealed class BrowserNetworkStatus(IJSRuntime js) : INetworkStatus, IAsyncDisposable
{
    internal const string ModulePath = "./_content/Wasl.Client.Web/js/wasl-network.js";

    private IJSObjectReference? _module;
    private DotNetObjectReference<BrowserNetworkStatus>? _self;
    private bool _started;

    public bool IsOnline { get; private set; } = true;

    public event Action? Changed;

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
            IsOnline = await _module.InvokeAsync<bool>("watch", cancellationToken, _self);
        }
        catch (JSException)
        {
            // Navigateur qui ne sait pas le dire : on reste « en ligne », les échecs réseau sont de toute façon gardés avec leur cause.
            _started = false;
        }
    }

    /// <summary>Appelé par le module JavaScript.</summary>
    [JSInvokable]
    public void OnChanged(bool online)
    {
        if (IsOnline == online)
        {
            return;
        }

        IsOnline = online;
        Changed?.Invoke();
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
