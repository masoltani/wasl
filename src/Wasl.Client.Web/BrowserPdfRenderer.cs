using Microsoft.JSInterop;
using Wasl.Application;

namespace Wasl.Client.Web;

/// <summary>Rend les pages d'un PDF avec pdf.js dans le navigateur (module <c>wasl-pdf.js</c>).</summary>
internal sealed class BrowserPdfRenderer(IJSRuntime js) : IPdfRenderer, IAsyncDisposable
{
    internal const string ModulePath = "./_content/Wasl.Client.Web/js/wasl-pdf.js";

    private IJSObjectReference? _module;

    /// <summary>Forme de la réponse du module JavaScript.</summary>
    internal sealed class Result
    {
        public string Status { get; set; } = "unreadable";

        public int Total { get; set; }

        public List<BrowserImageResizer.Result> Pages { get; set; } = [];
    }

    public async Task<PdfRenderResult> RenderPagesAsync(byte[] pdf, int maxSide, int maxPages, CancellationToken cancellationToken = default)
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath);
            var result = await _module.InvokeAsync<Result?>(
                "renderPages", cancellationToken, pdf, maxSide, BrowserImageResizer.JpegQuality, maxPages);
            return Map(result);
        }
        catch (JSException)
        {
            return new PdfRenderResult(PdfRenderStatus.Unreadable, [], 0);
        }
    }

    /// <summary>Traduit la réponse du module ; toute valeur inattendue est traitée comme un fichier illisible.</summary>
    internal static PdfRenderResult Map(Result? result)
    {
        if (result is null)
        {
            return new PdfRenderResult(PdfRenderStatus.Unreadable, [], 0);
        }

        return result.Status switch
        {
            "success" when result.Pages.Count > 0 => new PdfRenderResult(
                PdfRenderStatus.Success,
                result.Pages.Select(page => new ResizedImage(page.Data, page.Mime, page.Width, page.Height)).ToList(),
                result.Total),
            "tooManyPages" => new PdfRenderResult(PdfRenderStatus.TooManyPages, [], result.Total),
            _ => new PdfRenderResult(PdfRenderStatus.Unreadable, [], result.Total),
        };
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
