using AwesomeAssertions;
using Microsoft.JSInterop;
using Wasl.Application;

namespace Wasl.Client.Web.Tests;

public class BrowserFileSaverTests
{
    private static readonly TextFile File = new("wasl-sauvegarde-2026-12-07.json", "application/json", "{}");

    private static (BrowserFileSaver Saver, FakeJsRuntime Runtime, FakeJsModule Module) CreateSut()
    {
        var module = new FakeJsModule();
        var runtime = new FakeJsRuntime(module);
        return (new BrowserFileSaver(runtime), runtime, module);
    }

    [Fact]
    public async Task SaveAsync_downloads_the_file_through_the_files_module()
    {
        // Arrange
        var (saver, runtime, module) = CreateSut();

        // Act
        var result = await saver.SaveAsync(File);

        // Assert
        result.Should().Be(FileSaveResult.Saved);
        runtime.Imports.Should().Equal("./_content/Wasl.Client.Web/js/wasl-files.js");
        var call = module.Calls.Single();
        call.Function.Should().Be("download");
        call.Args.Should().Equal(File.Name, File.MimeType, File.Content);
    }

    [Fact]
    public async Task The_module_is_imported_once()
    {
        // Arrange
        var (saver, runtime, _) = CreateSut();

        // Act
        await saver.SaveAsync(File);
        await saver.SaveAsync(File);

        // Assert
        runtime.Imports.Should().HaveCount(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CanShareAsync_returns_what_the_browser_says(bool supported)
    {
        // Arrange
        var (saver, _, module) = CreateSut();
        module.Handlers["canShareFiles"] = _ => supported;

        // Act
        var result = await saver.CanShareAsync();

        // Assert
        result.Should().Be(supported);
    }

    [Theory]
    [InlineData("shared", FileSaveResult.Shared)]
    [InlineData("cancelled", FileSaveResult.Cancelled)]
    public async Task ShareAsync_reports_how_the_share_ended_without_downloading(string answer, FileSaveResult expected)
    {
        // Arrange
        var (saver, _, module) = CreateSut();
        module.Handlers["share"] = _ => answer;

        // Act
        var result = await saver.ShareAsync(File);

        // Assert
        result.Should().Be(expected);
        module.Calls.Select(c => c.Function).Should().Equal("share");
    }

    [Fact]
    public async Task ShareAsync_falls_back_to_a_download_when_sharing_fails()
    {
        // Arrange
        var (saver, _, module) = CreateSut();
        module.Handlers["share"] = _ => "failed";

        // Act
        var result = await saver.ShareAsync(File);

        // Assert
        result.Should().Be(FileSaveResult.Saved);
        module.Calls.Select(c => c.Function).Should().Equal("share", "download");
    }

    [Fact]
    public async Task ShareAsync_falls_back_to_a_download_when_the_call_throws()
    {
        // Arrange
        var (saver, _, module) = CreateSut();
        module.Handlers["share"] = _ => throw new JSException("boom");

        // Act
        var result = await saver.ShareAsync(File);

        // Assert
        result.Should().Be(FileSaveResult.Saved);
        module.Calls.Select(c => c.Function).Should().Equal("share", "download");
    }

    [Fact]
    public async Task DisposeAsync_releases_the_module()
    {
        // Arrange
        var (saver, _, module) = CreateSut();
        await saver.SaveAsync(File);

        // Act
        await saver.DisposeAsync();

        // Assert
        module.Disposed.Should().Be(1);
    }
}
