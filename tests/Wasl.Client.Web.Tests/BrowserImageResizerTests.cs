using AwesomeAssertions;
using Microsoft.JSInterop;

namespace Wasl.Client.Web.Tests;

public class BrowserImageResizerTests
{
    private static (BrowserImageResizer Resizer, FakeJsRuntime Runtime, FakeJsModule Module) CreateSut()
    {
        var module = new FakeJsModule();
        var runtime = new FakeJsRuntime(module);
        return (new BrowserImageResizer(runtime), runtime, module);
    }

    [Fact]
    public async Task ResizeAsync_calls_the_images_module_and_maps_the_answer()
    {
        // Arrange
        var (resizer, runtime, module) = CreateSut();
        module.Handlers["resize"] = _ => new BrowserImageResizer.Result { Data = "QUJD", Mime = "image/jpeg", Width = 1600, Height = 1067 };
        byte[] content = [1, 2, 3];

        // Act
        var result = await resizer.ResizeAsync(content, "image/png", 1600);

        // Assert
        result.Should().NotBeNull();
        result!.Base64.Should().Be("QUJD");
        result.MimeType.Should().Be("image/jpeg");
        (result.Width, result.Height).Should().Be((1600, 1067));
        runtime.Imports.Should().Equal("./_content/Wasl.Client.Web/js/wasl-images.js");
        var call = module.Calls.Single();
        call.Function.Should().Be("resize");
        call.Args.Should().Equal(content, "image/png", 1600, BrowserImageResizer.JpegQuality);
    }

    [Fact]
    public async Task ResizeAsync_returns_null_when_the_image_cannot_be_read()
    {
        // Arrange
        var (resizer, _, module) = CreateSut();
        module.Handlers["resize"] = _ => null;

        // Act
        var result = await resizer.ResizeAsync([1], "image/heic", 1600);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task ResizeAsync_returns_null_on_a_javascript_failure()
    {
        // Arrange
        var (resizer, _, module) = CreateSut();
        module.Handlers["resize"] = _ => throw new JSException("boom");

        // Act
        var result = await resizer.ResizeAsync([1], "image/png", 1600);

        // Assert
        result.Should().BeNull();
    }
}
