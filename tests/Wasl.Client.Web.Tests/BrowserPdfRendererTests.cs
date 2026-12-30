using AwesomeAssertions;
using Microsoft.JSInterop;
using Wasl.Application;

namespace Wasl.Client.Web.Tests;

public class BrowserPdfRendererTests
{
    private static (BrowserPdfRenderer Renderer, FakeJsRuntime Runtime, FakeJsModule Module) CreateSut()
    {
        var module = new FakeJsModule();
        var runtime = new FakeJsRuntime(module);
        return (new BrowserPdfRenderer(runtime), runtime, module);
    }

    [Fact]
    public async Task RenderPagesAsync_calls_the_pdf_module_and_maps_every_page()
    {
        // Arrange
        var (renderer, runtime, module) = CreateSut();
        module.Handlers["renderPages"] = _ => new BrowserPdfRenderer.Result
        {
            Status = "success",
            Total = 2,
            Pages =
            [
                new BrowserImageResizer.Result { Data = "QQ==", Mime = "image/jpeg", Width = 800, Height = 1600 },
                new BrowserImageResizer.Result { Data = "Qg==", Mime = "image/jpeg", Width = 800, Height = 1200 },
            ],
        };
        byte[] pdf = [37, 80, 68, 70];

        // Act
        var result = await renderer.RenderPagesAsync(pdf, 1600, 8);

        // Assert
        result.Status.Should().Be(PdfRenderStatus.Success);
        result.TotalPages.Should().Be(2);
        result.Pages.Select(page => page.Base64).Should().Equal("QQ==", "Qg==");
        runtime.Imports.Should().Equal("./_content/Wasl.Client.Web/js/wasl-pdf.js");
        var call = module.Calls.Single();
        call.Function.Should().Be("renderPages");
        call.Args.Should().Equal(pdf, 1600, BrowserImageResizer.JpegQuality, 8);
    }

    [Fact]
    public async Task RenderPagesAsync_reports_too_many_pages_with_the_real_count()
    {
        // Arrange
        var (renderer, _, module) = CreateSut();
        module.Handlers["renderPages"] = _ => new BrowserPdfRenderer.Result { Status = "tooManyPages", Total = 30 };

        // Act
        var result = await renderer.RenderPagesAsync([1], 1600, 8);

        // Assert
        result.Status.Should().Be(PdfRenderStatus.TooManyPages);
        result.TotalPages.Should().Be(30);
        result.Pages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("unreadable")]
    [InlineData("n'importe quoi")]
    public async Task RenderPagesAsync_treats_any_other_status_as_unreadable(string status)
    {
        // Arrange
        var (renderer, _, module) = CreateSut();
        module.Handlers["renderPages"] = _ => new BrowserPdfRenderer.Result { Status = status };

        // Act
        var result = await renderer.RenderPagesAsync([1], 1600, 8);

        // Assert
        result.Status.Should().Be(PdfRenderStatus.Unreadable);
    }

    [Fact]
    public async Task RenderPagesAsync_treats_a_success_without_page_as_unreadable()
    {
        // Arrange
        var (renderer, _, module) = CreateSut();
        module.Handlers["renderPages"] = _ => new BrowserPdfRenderer.Result { Status = "success", Total = 1 };

        // Act
        var result = await renderer.RenderPagesAsync([1], 1600, 8);

        // Assert
        result.Status.Should().Be(PdfRenderStatus.Unreadable);
    }

    [Fact]
    public async Task RenderPagesAsync_returns_unreadable_on_a_javascript_failure()
    {
        // Arrange
        var (renderer, _, module) = CreateSut();
        module.Handlers["renderPages"] = _ => throw new JSException("boom");

        // Act
        var result = await renderer.RenderPagesAsync([1], 1600, 8);

        // Assert
        result.Status.Should().Be(PdfRenderStatus.Unreadable);
    }
}
