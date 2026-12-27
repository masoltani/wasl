using AwesomeAssertions;
using Microsoft.JSInterop;

namespace Wasl.Client.Web.Tests;

public class BrowserUpdateNotifierTests
{
    private static (BrowserUpdateNotifier Notifier, FakeJsRuntime Runtime, FakeJsModule Module) CreateSut()
    {
        var module = new FakeJsModule();
        var runtime = new FakeJsRuntime(module);
        return (new BrowserUpdateNotifier(runtime), runtime, module);
    }

    [Fact]
    public async Task StartAsync_loads_the_updates_module_and_starts_watching_with_a_callback_to_the_notifier()
    {
        // Arrange
        var (notifier, runtime, module) = CreateSut();

        // Act
        await notifier.StartAsync();

        // Assert
        runtime.Imports.Should().Equal("./_content/Wasl.Client.Web/js/wasl-updates.js");
        var call = module.Calls.Single();
        call.Function.Should().Be("watch");
        call.Args.Should().ContainSingle().Which.Should().BeOfType<DotNetObjectReference<BrowserUpdateNotifier>>()
            .Which.Value.Should().BeSameAs(notifier);
    }

    [Fact]
    public async Task StartAsync_watches_only_once()
    {
        // Arrange
        var (notifier, _, module) = CreateSut();

        // Act
        await notifier.StartAsync();
        await notifier.StartAsync();

        // Assert
        module.Calls.Count(c => c.Function == "watch").Should().Be(1);
    }

    [Fact]
    public async Task StartAsync_does_not_throw_when_the_browser_cannot_load_the_module_and_can_be_retried()
    {
        // Arrange
        var (notifier, runtime, module) = CreateSut();
        runtime.ImportError = new JSException("indisponible");

        // Act
        await notifier.StartAsync();
        runtime.ImportError = null;
        await notifier.StartAsync();

        // Assert
        notifier.IsUpdateReady.Should().BeFalse();
        module.Calls.Count(c => c.Function == "watch").Should().Be(1);
    }

    [Fact]
    public void OnUpdateReady_marks_the_update_ready_and_raises_the_event_once()
    {
        // Arrange
        var (notifier, _, _) = CreateSut();
        var raised = 0;
        notifier.UpdateReady += () => raised++;

        // Act
        notifier.OnUpdateReady();
        notifier.OnUpdateReady();

        // Assert
        notifier.IsUpdateReady.Should().BeTrue();
        raised.Should().Be(1);
    }

    [Fact]
    public async Task ApplyAsync_does_nothing_while_no_update_is_ready()
    {
        // Arrange
        var (notifier, _, module) = CreateSut();
        await notifier.StartAsync();

        // Act
        var applied = await notifier.ApplyAsync();

        // Assert
        applied.Should().BeFalse();
        module.Calls.Should().NotContain(c => c.Function == "apply");
    }

    [Fact]
    public async Task ApplyAsync_asks_the_module_to_activate_the_new_version_when_one_is_ready()
    {
        // Arrange
        var (notifier, _, module) = CreateSut();
        module.Handlers["apply"] = _ => true;
        await notifier.StartAsync();
        notifier.OnUpdateReady();

        // Act
        var applied = await notifier.ApplyAsync();

        // Assert
        applied.Should().BeTrue();
        module.Calls.Should().Contain(c => c.Function == "apply");
    }

    [Fact]
    public async Task ApplyAsync_returns_false_when_the_call_fails()
    {
        // Arrange
        var (notifier, _, module) = CreateSut();
        module.Handlers["apply"] = _ => throw new JSException("boom");
        await notifier.StartAsync();
        notifier.OnUpdateReady();

        // Act
        var applied = await notifier.ApplyAsync();

        // Assert
        applied.Should().BeFalse();
    }
}
