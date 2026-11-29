using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow.Testing.Xunit.Tests;

internal sealed class Journal
{
    public List<string> Entries { get; } = [];
}

internal sealed class RecordingResource(ResourceContext context, Journal journal) : IIntegrationResource
{
    public string Name => context.Name;

    public ResourceState State => context.State;

    public IReadOnlyCollection<string> Dependencies => [];

    public ReadinessOptions Readiness => ReadinessOptions.Default;

    public Task StartAsync(CancellationToken cancellationToken) => Record("start");

    public Task<ReadinessResult> CheckReadinessAsync(CancellationToken cancellationToken) =>
        Task.FromResult(ReadinessResult.Ready);

    public Task StopAsync(CancellationToken cancellationToken) => Record("stop");

    private Task Record(string entry)
    {
        journal.Entries.Add(entry);
        return Task.CompletedTask;
    }
}

internal sealed class RecordingFixture(bool failOnStarted = false, bool failOnStopping = false) : IntegrationEnvironmentFixture
{
    public Journal Journal { get; } = new();

    protected override void Configure(IIntegrationEnvironmentBuilder builder) =>
        builder.AddResource("recorder", context => new RecordingResource(context, Journal));

    protected override ValueTask OnStartedAsync(CancellationToken cancellationToken)
    {
        Journal.Entries.Add($"started:{Environment.State}");
        return failOnStarted ? throw new InvalidOperationException("migration failed") : ValueTask.CompletedTask;
    }

    protected override ValueTask OnStoppingAsync()
    {
        Journal.Entries.Add($"stopping:{Environment.State}");
        return failOnStopping ? throw new InvalidOperationException("nothing to flush") : ValueTask.CompletedTask;
    }
}

public class FixtureTests
{
    [Fact]
    public async Task Starts_and_disposes_around_the_hooks()
    {
        var fixture = new RecordingFixture();
        Assert.Throws<InvalidOperationException>(() => fixture.Environment);

        await fixture.InitializeAsync();
        await fixture.DisposeAsync();
        await fixture.DisposeAsync();

        Assert.Equal(["start", "started:Running", "stopping:Running", "stop"], fixture.Journal.Entries);
    }

    [Fact]
    public async Task A_failing_cleanup_does_not_hide_why_initialization_failed()
    {
        var fixture = new RecordingFixture(failOnStarted: true, failOnStopping: true);

        var error = await Assert.ThrowsAsync<AggregateException>(async () => await fixture.InitializeAsync());

        Assert.Equal(["migration failed", "nothing to flush"], error.InnerExceptions.Select(inner => inner.Message));
        Assert.Equal("stop", fixture.Journal.Entries[^1]);
    }

    [Fact]
    public async Task Cleans_up_when_the_started_hook_fails()
    {
        var fixture = new RecordingFixture(failOnStarted: true);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await fixture.InitializeAsync());

        Assert.Equal(["start", "started:Running", "stopping:Running", "stop"], fixture.Journal.Entries);
    }
}
