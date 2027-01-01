using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Wasl.Application;
using Wasl.Client.Core.Storage;

namespace Wasl.Client.Web;

public static class DependencyInjection
{
    /// <summary>
    /// Enregistre les services du navigateur : le stockage (IndexedDB, avec l'initialiseur appelé au démarrage) la remise de fichiers (téléchargement, partage), la détection des mises à jour de la PWA, le chiffrement de la clé d'IA (WebCrypto) et la réduction des images (canvas) le rendu des pages d'un PDF (pdf.js) et l'état du réseau.
    /// À combiner avec <c>AddDocumentRepository</c> pour chaque type d'entité.
    /// </summary>
    public static IServiceCollection AddWaslBrowserStorage(this IServiceCollection services)
    {
        services.TryAddSingleton<IndexedDbConnection>();
        services.TryAddSingleton<IStorageInitializer>(provider => provider.GetRequiredService<IndexedDbConnection>());
        services.TryAddSingleton<IDocumentStore, IndexedDbDocumentStore>();
        services.TryAddSingleton<IFileSaver, BrowserFileSaver>();
        services.TryAddSingleton<IUpdateNotifier, BrowserUpdateNotifier>();
        services.TryAddSingleton<ISecretCipher, BrowserSecretCipher>();
        services.TryAddSingleton<IImageResizer, BrowserImageResizer>();
        services.TryAddSingleton<IPdfRenderer, BrowserPdfRenderer>();
        services.TryAddSingleton<INetworkStatus, BrowserNetworkStatus>();
        return services;
    }
}
