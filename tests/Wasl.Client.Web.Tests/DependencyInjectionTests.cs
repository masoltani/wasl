using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Wasl.Application;
using Wasl.Client.Core;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Client.Web.Tests;

public class DependencyInjectionTests
{
    public sealed class Sample : Entity;

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IJSRuntime>(new FakeJsRuntime(new FakeJsModule()));
        services.AddWaslClientCore().AddWaslBrowserStorage().AddDocumentRepository<Sample>("samples");
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task AddWaslBrowserStorage_provides_the_initializer_and_the_document_store()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var initializer = provider.GetService<IStorageInitializer>();
        var store = provider.GetService<IDocumentStore>();

        // Assert
        initializer.Should().NotBeNull();
        store.Should().NotBeNull();
    }

    [Fact]
    public async Task The_initializer_is_the_connection_used_by_the_document_store()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var initializer = provider.GetRequiredService<IStorageInitializer>();

        // Assert
        initializer.Should().BeSameAs(provider.GetRequiredService<IndexedDbConnection>());
    }

    [Fact]
    public async Task AddDocumentRepository_provides_a_persistent_repository()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var repository = provider.GetRequiredService<IRepository<Sample>>();

        // Assert
        repository.Should().BeOfType<DocumentRepository<Sample>>();
    }

    [Fact]
    public async Task AddWaslBrowserStorage_provides_the_browser_file_saver()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var saver = provider.GetRequiredService<IFileSaver>();

        // Assert
        saver.Should().BeOfType<BrowserFileSaver>();
    }

    [Fact]
    public async Task AddWaslBrowserStorage_provides_one_update_notifier()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var first = provider.GetRequiredService<IUpdateNotifier>();
        var second = provider.GetRequiredService<IUpdateNotifier>();

        // Assert
        first.Should().BeOfType<BrowserUpdateNotifier>();
        second.Should().BeSameAs(first);
    }

    [Fact]
    public async Task AddWaslBrowserStorage_provides_the_secret_cipher()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var cipher = provider.GetService<ISecretCipher>();

        // Assert
        cipher.Should().BeOfType<BrowserSecretCipher>();
    }

    [Fact]
    public async Task AddWaslBrowserStorage_provides_the_image_resizer()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var resizer = provider.GetService<IImageResizer>();

        // Assert
        resizer.Should().BeOfType<BrowserImageResizer>();
    }

    [Fact]
    public async Task AddWaslBrowserStorage_provides_the_pdf_renderer()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        var renderer = provider.GetService<IPdfRenderer>();

        // Assert
        renderer.Should().BeOfType<BrowserPdfRenderer>();
    }
}
