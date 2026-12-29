using System.Net;
using AwesomeAssertions;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class AiConnectionTesterTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return await respond(request, cancellationToken);
        }
    }

    private static FakeHandler Replying(HttpStatusCode status) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status)));

    private static AiSettings OpenAi(string endpoint = "https://api.example.com/v1/") => new()
    {
        Protocol = AiProtocol.OpenAiCompatible,
        Endpoint = endpoint,
        Model = "mon-modele",
    };

    [Fact]
    public async Task TestAsync_sends_a_chat_completions_request_with_the_bearer_key()
    {
        // Arrange
        var handler = Replying(HttpStatusCode.OK);
        var sut = new AiConnectionTester(new HttpClient(handler));

        // Act
        var result = await sut.TestAsync(OpenAi(), " cle-secrete ");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.HttpStatus.Should().Be(200);
        handler.Request!.Method.Should().Be(HttpMethod.Post);
        handler.Request.RequestUri!.ToString().Should().Be("https://api.example.com/v1/chat/completions");
        handler.Request.Headers.GetValues("Authorization").Should().Equal("Bearer cle-secrete");
        handler.Body.Should().Contain("\"model\":\"mon-modele\"").And.Contain("\"messages\"");
    }

    [Fact]
    public async Task TestAsync_sends_an_anthropic_messages_request_with_the_api_key_header()
    {
        // Arrange
        var handler = Replying(HttpStatusCode.OK);
        var sut = new AiConnectionTester(new HttpClient(handler));
        var settings = new AiSettings { Protocol = AiProtocol.AnthropicMessages, Endpoint = "https://api.anthropic.com", Model = "m" };

        // Act
        var result = await sut.TestAsync(settings, "cle-secrete");

        // Assert
        result.IsSuccess.Should().BeTrue();
        handler.Request!.RequestUri!.ToString().Should().Be("https://api.anthropic.com/v1/messages");
        handler.Request.Headers.GetValues("x-api-key").Should().Equal("cle-secrete");
        handler.Request.Headers.GetValues("anthropic-version").Should().ContainSingle();
        handler.Request.Headers.GetValues("anthropic-dangerous-direct-browser-access").Should().Equal("true");
        handler.Request.Headers.Contains("Authorization").Should().BeFalse();
        handler.Body.Should().Contain("\"max_tokens\"");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, AiTestOutcome.KeyRejected)]
    [InlineData(HttpStatusCode.Forbidden, AiTestOutcome.KeyRejected)]
    [InlineData(HttpStatusCode.TooManyRequests, AiTestOutcome.QuotaOrRateLimit)]
    [InlineData(HttpStatusCode.PaymentRequired, AiTestOutcome.QuotaOrRateLimit)]
    [InlineData(HttpStatusCode.NotFound, AiTestOutcome.NotFound)]
    [InlineData(HttpStatusCode.BadRequest, AiTestOutcome.BadRequest)]
    [InlineData(HttpStatusCode.UnprocessableEntity, AiTestOutcome.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError, AiTestOutcome.ServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable, AiTestOutcome.ServerError)]
    [InlineData(HttpStatusCode.Conflict, AiTestOutcome.Unexpected)]
    public async Task TestAsync_explains_the_failure_from_the_status_code(HttpStatusCode status, AiTestOutcome expected)
    {
        // Arrange
        var sut = new AiConnectionTester(new HttpClient(Replying(status)));

        // Act
        var result = await sut.TestAsync(OpenAi(), "cle");

        // Assert
        result.Outcome.Should().Be(expected);
        result.HttpStatus.Should().Be((int)status);
        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task TestAsync_reports_a_blocked_call_when_the_network_fails()
    {
        // Arrange
        var handler = new FakeHandler((_, _) => throw new HttpRequestException("Failed to fetch"));
        var sut = new AiConnectionTester(new HttpClient(handler));

        // Act
        var result = await sut.TestAsync(OpenAi(), "cle");

        // Assert
        result.Outcome.Should().Be(AiTestOutcome.Blocked);
        result.HttpStatus.Should().BeNull();
    }

    [Fact]
    public async Task TestAsync_reports_a_timeout_when_the_provider_does_not_answer()
    {
        // Arrange
        var handler = new FakeHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var sut = new AiConnectionTester(new HttpClient(handler), TimeSpan.FromMilliseconds(50));

        // Act
        var result = await sut.TestAsync(OpenAi(), "cle");

        // Assert
        result.Outcome.Should().Be(AiTestOutcome.Timeout);
    }

    [Fact]
    public async Task TestAsync_lets_the_caller_cancel()
    {
        // Arrange
        var handler = new FakeHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var sut = new AiConnectionTester(new HttpClient(handler));
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        // Act
        var act = () => sut.TestAsync(OpenAi(), "cle", source.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task TestAsync_sends_nothing_when_the_settings_are_unusable()
    {
        // Arrange
        var handler = Replying(HttpStatusCode.OK);
        var sut = new AiConnectionTester(new HttpClient(handler));

        // Act
        var badEndpoint = await sut.TestAsync(OpenAi("http://exemple.org/v1"), "cle");
        var noModel = await sut.TestAsync(new AiSettings { Endpoint = "https://api.example.com/v1" }, "cle");
        var noKey = await sut.TestAsync(OpenAi(), "  ");

        // Assert
        badEndpoint.Outcome.Should().Be(AiTestOutcome.InvalidEndpoint);
        noModel.Outcome.Should().Be(AiTestOutcome.ModelMissing);
        noKey.Outcome.Should().Be(AiTestOutcome.NoKey);
        handler.Request.Should().BeNull();
    }
}
