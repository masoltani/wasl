using AwesomeAssertions;
using Microsoft.JSInterop;

namespace Wasl.Client.Web.Tests;

public class BrowserNetworkStatusTests
{
    private static (BrowserNetworkStatus Status, FakeJsRuntime Runtime, FakeJsModule Module) CreateSut()
    {
        var module = new FakeJsModule();
        var runtime = new FakeJsRuntime(module);
        return (new BrowserNetworkStatus(runtime), runtime, module);
    }

    [Fact]
    public async Task StartAsync_loads_the_module_watches_and_takes_the_initial_state()
    {
        // Arrange
        var (status, runtime, module) = CreateSut();
        module.Handlers["watch"] = _ => false;

        // Act
        await status.StartAsync();

        // Assert
        runtime.Imports.Should().Equal("./_content/Wasl.Client.Web/js/wasl-network.js");
        module.Calls.Single().Function.Should().Be("watch");
        status.IsOnline.Should().BeFalse();
    }

    [Fact]
    public async Task StartAsync_watches_only_once()
    {
        // Arrange
        var (status, _, module) = CreateSut();
        module.Handlers["watch"] = _ => true;

        // Act
        await status.StartAsync();
        await status.StartAsync();

        // Assert
        module.Calls.Count(call => call.Function == "watch").Should().Be(1);
    }

    [Fact]
    public async Task StartAsync_stays_online_when_the_module_cannot_load()
    {
        // Arrange
        var (status, runtime, _) = CreateSut();
        runtime.ImportError = new JSException("boom");

        // Act
        var act = () => status.StartAsync();

        // Assert
        await act.Should().NotThrowAsync();
        status.IsOnline.Should().BeTrue();
    }

    [Fact]
    public void OnChanged_raises_the_event_only_when_the_state_changes()
    {
        // Arrange
        var (status, _, _) = CreateSut();
        var raised = 0;
        status.Changed += () => raised++;

        // Act
        status.OnChanged(true);
        status.OnChanged(false);
        status.OnChanged(false);
        status.OnChanged(true);

        // Assert
        raised.Should().Be(2);
        status.IsOnline.Should().BeTrue();
    }
}
