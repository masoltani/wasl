using AutoFixture;
using AwesomeAssertions;
using Microsoft.JSInterop;
using Wasl.Application;

namespace Wasl.Client.Web.Tests;

public class IndexedDbDocumentStoreTests
{
    private readonly Fixture _fixture = new();

    private static (IndexedDbDocumentStore Store, FakeJsModule Module, FakeJsRuntime Runtime) CreateSut(OpenResult? opened = null)
    {
        var module = new FakeJsModule();
        module.Handlers["open"] = _ => opened ?? new OpenResult(null, null);
        module.Handlers["requestPersistence"] = _ => "granted";
        var runtime = new FakeJsRuntime(module);
        return (new IndexedDbDocumentStore(new IndexedDbConnection(runtime)), module, runtime);
    }

    [Fact]
    public async Task GetAsync_passes_collection_and_key_to_the_module()
    {
        // Arrange
        var (store, module, _) = CreateSut();
        var collection = _fixture.Create<string>();
        var key = _fixture.Create<string>();
        var json = _fixture.Create<string>();
        module.Handlers["get"] = _ => json;

        // Act
        var result = await store.GetAsync(collection, key);

        // Assert
        result.Should().Be(json);
        module.Calls.Last().Args.Should().Equal(collection, key);
    }

    [Fact]
    public async Task GetAsync_returns_null_when_the_module_finds_nothing()
    {
        // Arrange
        var (store, _, _) = CreateSut();

        // Act
        var result = await store.GetAsync("receipts", "absent");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task ListAsync_returns_every_document()
    {
        // Arrange
        var (store, module, _) = CreateSut();
        var documents = _fixture.CreateMany<string>(3).ToArray();
        module.Handlers["getAll"] = _ => documents;

        // Act
        var result = await store.ListAsync("receipts");

        // Assert
        result.Should().Equal(documents);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddAsync_returns_what_the_module_reports(bool added)
    {
        // Arrange
        var (store, module, _) = CreateSut();
        module.Handlers["add"] = _ => added;

        // Act
        var result = await store.AddAsync("receipts", "{}");

        // Assert
        result.Should().Be(added);
    }

    [Fact]
    public async Task PutAsync_sends_the_document_to_the_module()
    {
        // Arrange
        var (store, module, _) = CreateSut();
        module.Handlers["put"] = _ => true;
        var json = _fixture.Create<string>();

        // Act
        await store.PutAsync("receipts", json);

        // Assert
        var call = module.Calls.Last();
        call.Function.Should().Be("put");
        call.Args.Should().Equal("receipts", json);
    }

    [Fact]
    public async Task Any_call_throws_when_storage_is_unavailable()
    {
        // Arrange
        var (store, _, _) = CreateSut(new OpenResult("unsupported", null));

        // Act
        var act = () => store.GetAsync("receipts", "key");

        // Assert
        await act.Should().ThrowAsync<StorageUnavailableException>();
    }

    [Fact]
    public async Task A_browser_error_becomes_a_storage_unavailable_exception()
    {
        // Arrange
        var (store, module, _) = CreateSut();
        module.Handlers["put"] = _ => throw new JSException("QuotaExceededError");

        // Act
        var act = () => store.PutAsync("receipts", "{}");

        // Assert
        (await act.Should().ThrowAsync<StorageUnavailableException>()).WithInnerException<JSException>();
    }
}
