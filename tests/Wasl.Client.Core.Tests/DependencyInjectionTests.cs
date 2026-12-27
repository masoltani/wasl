using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Wasl.Application;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Client.Core.Tests;

public class DependencyInjectionTests
{
    private sealed class Sample : Entity;

    [Fact]
    public void AddRepository_resolves_a_repository_for_the_entity_type()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddWaslClientCore()
            .AddRepository<Sample>();
        using var provider = services.BuildServiceProvider();

        // Act
        var repository = provider.GetRequiredService<IRepository<Sample>>();

        // Assert
        repository.Should().BeOfType<InMemoryRepository<Sample>>();
    }

    [Fact]
    public void AddRepository_shares_one_repository_per_entity_type()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddWaslClientCore()
            .AddRepository<Sample>();
        using var provider = services.BuildServiceProvider();

        // Act
        var first = provider.GetRequiredService<IRepository<Sample>>();
        var second = provider.GetRequiredService<IRepository<Sample>>();

        // Assert
        second.Should().BeSameAs(first);
    }

    [Fact]
    public async Task AddWaslClientCore_provides_the_backup_service()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddWaslClientCore()
            .AddRepository<AppSettings>();
        services.AddSingleton<IDocumentStore>(new InMemoryDocumentStore());
        await using var provider = services.BuildServiceProvider();

        // Act
        var backup = provider.GetRequiredService<IBackupService>();

        // Assert
        backup.Should().BeOfType<BackupService>();
    }
}
