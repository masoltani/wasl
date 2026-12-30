using Microsoft.JSInterop;
using Wasl.Application;

namespace Wasl.Client.Web;

/// <summary>Réduit l'image avec le canvas du navigateur (module <c>wasl-images.js</c>).</summary>
internal sealed class BrowserImageResizer(IJSRuntime js) : IImageResizer, IAsyncDisposable
{
    internal const string ModulePath = "./_content/Wasl.Client.Web/js/wasl-images.js";
    internal const double JpegQuality = 0.85;

    private IJSObjectReference? _module;

    /// <summary>Forme de la réponse du module JavaScript.</summary>
    internal sealed class Result
    {
        public string Data { get; set; } = string.Empty;

        public string Mime { get; set; } = "image/jpeg";

        public int Width { get; set; }

        public int Height { get; set; }
    }

    public async Task<ResizedImage?> ResizeAsync(byte[] content, string mimeType, int maxSide, CancellationToken cancellationToken = default)
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath);
            var result = await _module.InvokeAsync<Result?>("resize", cancellationToken, content, mimeType, maxSide, JpegQuality);
            return result is null ? null : new ResizedImage(result.Data, result.Mime, result.Width, result.Height);
        }
        catch (JSException)
        {
            return null;
        }
    }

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
