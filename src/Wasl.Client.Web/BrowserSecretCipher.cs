using Microsoft.JSInterop;
using Wasl.Application;

namespace Wasl.Client.Web;

/// <summary>Chiffre la clé d'IA avec WebCrypto (module <c>wasl-secrets.js</c>) : PBKDF2 pour la phrase secrète, AES-GCM pour le contenu.</summary>
internal sealed class BrowserSecretCipher(IJSRuntime js) : ISecretCipher, IAsyncDisposable
{
    internal const string ModulePath = "./_content/Wasl.Client.Web/js/wasl-secrets.js";

    private IJSObjectReference? _module;

    public async Task<string> EncryptAsync(string passphrase, string plaintext, CancellationToken cancellationToken = default)
    {
        try
        {
            var module = await GetModuleAsync(cancellationToken);
            return await module.InvokeAsync<string>("encrypt", cancellationToken, passphrase, plaintext);
        }
        catch (JSException exception)
        {
            throw new SecretCipherException("Le chiffrement est indisponible sur cet appareil.", exception);
        }
    }

    public async Task<string?> DecryptAsync(string passphrase, string encrypted, CancellationToken cancellationToken = default)
    {
        try
        {
            var module = await GetModuleAsync(cancellationToken);
            return await module.InvokeAsync<string?>("decrypt", cancellationToken, passphrase, encrypted);
        }
        catch (JSException exception)
        {
            throw new SecretCipherException("Le chiffrement est indisponible sur cet appareil.", exception);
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
