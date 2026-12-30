using System.Text;
using AwesomeAssertions;

namespace Wasl.Application.Tests;

public class IntakeFilesTests
{
    private static byte[] Bytes(string text) => Encoding.ASCII.GetBytes(text);

    [Theory]
    [InlineData("application/pdf")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("image/png")]
    public void Detect_recognises_a_pdf_by_its_content_whatever_the_announced_type(string? contentType)
    {
        // Arrange
        var content = Bytes("%PDF-1.7\n...");

        // Act
        var kind = IntakeFiles.Detect(content, contentType);

        // Assert
        kind.Should().Be(IntakeFileKind.Pdf);
    }

    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("IMAGE/PNG")]
    [InlineData("image/heic")]
    public void Detect_accepts_an_announced_image_type(string contentType)
    {
        // Arrange / Act
        var kind = IntakeFiles.Detect([1, 2, 3], contentType);

        // Assert
        kind.Should().Be(IntakeFileKind.Image);
    }

    [Theory]
    [InlineData("application/pdf")]
    [InlineData("text/plain")]
    [InlineData("application/zip")]
    [InlineData("")]
    [InlineData(null)]
    public void Detect_refuses_everything_else_including_a_fake_pdf(string? contentType)
    {
        // Arrange
        var content = Bytes("ceci n'est pas un pdf");

        // Act
        var kind = IntakeFiles.Detect(content, contentType);

        // Assert
        kind.Should().Be(IntakeFileKind.Unsupported);
    }

    [Fact]
    public void Detect_refuses_empty_content_without_an_image_type()
    {
        // Arrange / Act
        var kind = IntakeFiles.Detect([], "application/pdf");

        // Assert
        kind.Should().Be(IntakeFileKind.Unsupported);
    }
}
