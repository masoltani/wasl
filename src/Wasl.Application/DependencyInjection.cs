using Microsoft.Extensions.DependencyInjection;

namespace Wasl.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Enregistre les services de la couche application. Elle attend de l'hôte un <see cref="TimeProvider"/>
    /// (fourni par <c>AddWaslClientCore</c>) et un <c>IRepository&lt;Receipt&gt;</c>, un <c>IRepository&lt;AppSettings&gt;</c> et un <see cref="ISecretCipher"/> et un <see cref="IImageResizer"/> (fournis par l'hôte).
    /// </summary>
    public static IServiceCollection AddWaslApplication(this IServiceCollection services)
    {
        services.AddSingleton<PurchaseService>();
        services.AddSingleton<SpendingService>();
        services.AddSingleton(provider => new AiConnectionTester(provider.GetService<HttpClient>() ?? new HttpClient()));
        services.AddSingleton<AiConfigService>();
        services.AddSingleton<ReceiptDraftStore>();
        services.AddSingleton<ReviewSettingsService>();
        services.AddSingleton<ScanQueue>();
        services.AddSingleton<ProductService>();
        services.AddSingleton<IReceiptExtractor>(provider => new AiReceiptExtractor(
            provider.GetRequiredService<AiConfigService>(), provider.GetService<HttpClient>() ?? new HttpClient()));
        return services;
    }
}
