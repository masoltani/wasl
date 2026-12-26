using AwesomeAssertions;
using Microsoft.JSInterop;
using Wasl.Application;
using Wasl.Client.Core.Storage;

namespace Wasl.Client.Web.Tests;

public class IndexedDbConnectionTests
{
    private static (IndexedDbConnection Connection, FakeJsRuntime Runtime, FakeJsModule Module) CreateSut(
        OpenResult? opened = null, string persistence = "granted")
    {
        var module = new FakeJsModule();
        module.Handlers["open"] = _ => opened ?? new OpenResult(null, null);
        module.Handlers["requestPersistence"] = _ => persistence;
        var runtime = new FakeJsRuntime(module);
        return (new IndexedDbConnection(runtime), runtime, module);
    }

    [Fact]
    public async Task InitializeAsync_opens_the_database_with_the_shipped_migrations()
    {
        // Arrange
        var (connection, _, module) = CreateSut();

        // Act
        await connection.InitializeAsync();

        // Assert
        var call = module.Calls.Single(c => c.Function == "open");
        call.Args[0].Should().Be(SchemaMigrations.DatabaseName);
        call.Args[1].Should().BeSameAs(SchemaMigrations.All);
    }

    [Fact]
    public async Task InitializeAsync_loads_the_module_from_the_razor_library_static_assets()
    {
        // Arrange
        var (connection, runtime, _) = CreateSut();

        // Act
        await connection.InitializeAsync();

        // Assert
        runtime.Imports.Should().Equal("./_content/Wasl.Client.Web/js/wasl-storage.js");
    }

    [Theory]
    [InlineData("granted", PersistenceState.Granted)]
    [InlineData("denied", PersistenceState.Denied)]
    [InlineData("unsupported", PersistenceState.NotSupported)]
    public async Task InitializeAsync_reports_the_persistence_answer_and_stays_available(string answer, PersistenceState expected)
    {
        // Arrange
        var (connection, _, _) = CreateSut(persistence: answer);

        // Act
        var status = await connection.InitializeAsync();

        // Assert
        status.IsAvailable.Should().BeTrue();
        status.Persistence.Should().Be(expected);
    }

    [Theory]
    [InlineData("unsupported", StorageFailure.Unsupported)]
    [InlineData("schemaTooNew", StorageFailure.SchemaTooNew)]
    [InlineData("blocked", StorageFailure.BlockedByOtherTab)]
    [InlineData("unknown", StorageFailure.Unknown)]
    [InlineData("something-else", StorageFailure.Unknown)]
    public async Task InitializeAsync_maps_a_failure_from_the_browser(string failure, StorageFailure expected)
    {
        // Arrange
        var (connection, _, _) = CreateSut(new OpenResult(failure, "détail"));

        // Act
        var status = await connection.InitializeAsync();

        // Assert
        status.IsAvailable.Should().BeFalse();
        status.Failure.Should().Be(expected);
        status.Detail.Should().Be("détail");
    }

    [Fact]
    public async Task InitializeAsync_does_not_ask_for_persistence_when_the_database_did_not_open()
    {
        // Arrange
        var (connection, _, module) = CreateSut(new OpenResult("unsupported", null));

        // Act
        await connection.InitializeAsync();

        // Assert
        module.Calls.Should().NotContain(c => c.Function == "requestPersistence");
    }

    [Fact]
    public async Task InitializeAsync_turns_a_module_loading_error_into_an_unavailable_status()
    {
        // Arrange
        var (connection, runtime, _) = CreateSut();
        runtime.ImportError = new JSException("Failed to fetch dynamically imported module");

        // Act
        var status = await connection.InitializeAsync();

        // Assert
        status.Failure.Should().Be(StorageFailure.Unknown);
        status.Detail.Should().Contain("Failed to fetch");
    }

    [Fact]
    public async Task InitializeAsync_opens_only_once_after_a_success()
    {
        // Arrange
        var (connection, _, module) = CreateSut();
        await connection.InitializeAsync();

        // Act
        await connection.InitializeAsync();

        // Assert
        module.Calls.Count(c => c.Function == "open").Should().Be(1);
    }

    [Fact]
    public async Task InitializeAsync_tries_again_after_a_failure()
    {
        // Arrange
        var (connection, _, module) = CreateSut(new OpenResult("blocked", null));
        await connection.InitializeAsync();
        module.Handlers["open"] = _ => new OpenResult(null, null);

        // Act
        var status = await connection.InitializeAsync();

        // Assert
        status.IsAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task GetOpenModuleAsync_throws_when_storage_is_unavailable()
    {
        // Arrange
        var (connection, _, _) = CreateSut(new OpenResult("unsupported", null));

        // Act
        var act = () => connection.GetOpenModuleAsync(CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<StorageUnavailableException>();
    }

    [Fact]
    public async Task DisposeAsync_releases_the_module()
    {
        // Arrange
        var (connection, _, module) = CreateSut();
        await connection.InitializeAsync();

        // Act
        await connection.DisposeAsync();

        // Assert
        module.Disposed.Should().Be(1);
    }
}
