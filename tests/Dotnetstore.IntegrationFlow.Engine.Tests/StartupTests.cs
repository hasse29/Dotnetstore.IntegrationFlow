using System.Collections.Concurrent;
using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow.Engine.Tests;

public class StartupTests
{
    private readonly IIntegrationEnvironmentBuilder _builder = IntegrationEnvironment.CreateBuilder();
    private readonly ConcurrentQueue<string> _journal = new();

    private FakeResource Add(string name, params string[] dependencies) =>
        new FakeResource(name, dependencies) { Journal = _journal }.Register(_builder);

    [Fact]
    public async Task Starts_in_dependency_order_and_stops_in_reverse()
    {
        // Registered out of order on purpose.
        Add("api", "queue");
        Add("queue", "db");
        Add("db");
        await using var environment = await _builder.BuildAndStartAsync(Test.Token);

        Assert.Equal(EnvironmentState.Running, environment.State);
        Assert.All(environment.Resources, resource => Assert.Equal(ResourceState.Running, resource.State));

        await environment.StopAsync(Test.Token);

        Assert.Equal(
            ["start:db", "start:queue", "start:api", "stop:api", "stop:queue", "stop:db"],
            _journal);
        Assert.Equal(EnvironmentState.Stopped, environment.State);
        Assert.All(environment.Resources, resource => Assert.Equal(ResourceState.Stopped, resource.State));
    }

    [Fact]
    public async Task Independent_resources_start_in_parallel()
    {
        var first = Add("first");
        var second = Add("second");
        var releaseFirst = first.BlockStart();
        var releaseSecond = second.BlockStart();
        await using var environment = await _builder.BuildAsync(Test.Token);

        var start = environment.StartAsync(Test.Token);
        await first.StartEntered.Reached();
        await second.StartEntered.Reached();
        releaseFirst.Open();
        releaseSecond.Open();
        await start;

        Assert.Equal(EnvironmentState.Running, environment.State);
    }

    [Fact]
    public async Task Parallelism_limit_is_respected()
    {
        var running = 0;
        var maximum = 0;
        var entered = new SemaphoreSlim(0);
        var release = new SemaphoreSlim(0);

        for (var index = 0; index < 5; index++)
        {
            Add($"resource{index}").OnStart = async token =>
            {
                InterlockedMaximum(ref maximum, Interlocked.Increment(ref running));
                entered.Release();
                await release.WaitAsync(token);
                Interlocked.Decrement(ref running);
            };
        }

        await using var environment = await _builder.WithStartupParallelism(2).BuildAsync(Test.Token);
        var start = environment.StartAsync(Test.Token);

        Assert.True(await entered.WaitAsync(Test.HangGuard, Test.Token));
        Assert.True(await entered.WaitAsync(Test.HangGuard, Test.Token));
        release.Release(5);
        await start;

        Assert.Equal(2, maximum);
    }

    [Fact]
    public async Task Dependent_waits_for_readiness_not_only_start()
    {
        var time = new ObservableTimeProvider();
        var interval = TimeSpan.FromSeconds(3);
        var ready = false;
        var database = Add("db");
        database.Readiness = new ReadinessOptions(interval, TimeSpan.FromMinutes(1));
        database.OnProbe = _ => Task.FromResult(
            Volatile.Read(ref ready) ? ReadinessResult.Ready : ReadinessResult.NotReady("warming up"));
        var api = Add("api", "db");
        await using var environment = await _builder.WithTimeProvider(time).BuildAsync(Test.Token);

        var start = environment.StartAsync(Test.Token);
        await time.TimerCreated(interval);

        Assert.Equal(0, api.StartCount);
        Assert.Equal(ResourceState.Starting, database.State);

        Volatile.Write(ref ready, true);
        time.Advance(interval);
        await start;

        Assert.Equal(1, api.StartCount);
        Assert.Equal(2, database.ProbeCount);
    }

    [Fact]
    public async Task Failing_probe_is_retried()
    {
        var time = new ObservableTimeProvider();
        var interval = TimeSpan.FromSeconds(3);
        var database = Add("db");
        database.Readiness = new ReadinessOptions(interval, TimeSpan.FromMinutes(1));
        database.OnProbe = _ => database.ProbeCount == 1
            ? throw new InvalidOperationException("refused")
            : Task.FromResult(ReadinessResult.Ready);
        await using var environment = await _builder.WithTimeProvider(time).BuildAsync(Test.Token);

        var start = environment.StartAsync(Test.Token);
        await time.TimerCreated(interval);
        time.Advance(interval);
        await start;

        Assert.Equal(EnvironmentState.Running, environment.State);
    }

    [Fact]
    public async Task Readiness_timeout_reports_the_last_probe_and_cleans_up()
    {
        var time = new ObservableTimeProvider();
        var interval = TimeSpan.FromSeconds(3);
        var timeout = TimeSpan.FromSeconds(17);
        var database = Add("db");
        database.Readiness = new ReadinessOptions(interval, timeout);
        database.OnProbe = _ => Task.FromResult(ReadinessResult.NotReady("port closed"));
        await using var environment = await _builder.WithTimeProvider(time).BuildAsync(Test.Token);

        var start = environment.StartAsync(Test.Token);
        await time.TimerCreated(interval);
        time.Advance(timeout);

        var error = await Assert.ThrowsAsync<EnvironmentStartupException>(() => start);
        var failure = Assert.IsType<ReadinessTimeoutException>(Assert.Single(error.Failures));
        Assert.Equal("db", failure.ResourceName);
        Assert.Equal("port closed", failure.LastResult?.Description);
        Assert.Contains("port closed", error.Message, StringComparison.Ordinal);
        Assert.False(error.TimedOut);
        Assert.Equal(1, database.StopCount);
        Assert.Equal(EnvironmentState.Failed, environment.State);
    }

    [Theory]
    [InlineData("db")]
    [InlineData("queue")]
    [InlineData("api")]
    public async Task Failure_stops_everything_attempted_and_nothing_else(string failing)
    {
        string[] chain = ["db", "queue", "api"];
        var resources = new[] { Add("db"), Add("queue", "db"), Add("api", "queue") };
        var cause = new InvalidOperationException("boom");
        resources.Single(resource => resource.Name == failing).OnStart = _ => throw cause;
        await using var environment = await _builder.BuildAsync(Test.Token);

        var error = await Assert.ThrowsAsync<EnvironmentStartupException>(
            () => environment.StartAsync(Test.Token));

        var failure = Assert.Single(error.Failures);
        Assert.Equal(failing, failure.ResourceName);
        Assert.Same(cause, failure.InnerException);
        Assert.Empty(error.CleanupErrors);
        var attempted = chain.TakeWhile(name => name != failing).Append(failing).ToArray();
        Assert.Equal(
            attempted.Select(name => $"start:{name}").Concat(attempted.Reverse().Select(name => $"stop:{name}")),
            _journal);
        Assert.Equal(EnvironmentState.Failed, environment.State);
    }

    [Fact]
    public async Task Failure_cancels_other_starts_and_waits_for_them_before_cleanup()
    {
        var slow = Add("slow");
        var unwound = new Gate();
        slow.OnStart = async token =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            finally
            {
                _journal.Enqueue("unwound:slow");
                unwound.Open();
            }
        };
        var broken = Add("broken");
        broken.OnStart = async _ =>
        {
            await slow.StartEntered.Wait;
            throw new InvalidOperationException("boom");
        };
        await using var environment = await _builder.BuildAsync(Test.Token);

        var error = await Assert.ThrowsAsync<EnvironmentStartupException>(
            () => environment.StartAsync(Test.Token));

        Assert.Equal("broken", Assert.Single(error.Failures).ResourceName);
        Assert.True(unwound.IsOpen);
        var journal = _journal.ToList();
        Assert.True(journal.IndexOf("unwound:slow") < journal.IndexOf("stop:slow"));
    }

    [Fact]
    public async Task Cleanup_errors_are_reported_with_the_startup_failure()
    {
        Add("db").OnStop = _ => throw new InvalidOperationException("stuck");
        Add("api", "db").OnStart = _ => throw new InvalidOperationException("boom");
        await using var environment = await _builder.BuildAsync(Test.Token);

        var error = await Assert.ThrowsAsync<EnvironmentStartupException>(
            () => environment.StartAsync(Test.Token));

        Assert.Equal("api", Assert.Single(error.Failures).ResourceName);
        Assert.Equal("db", Assert.Single(error.CleanupErrors).ResourceName);
    }

    [Fact]
    public async Task BuildAndStart_disposes_the_environment_when_startup_fails()
    {
        var database = Add("db");
        var attempts = 0;
        database.OnStop = _ => ++attempts == 1
            ? throw new InvalidOperationException("stuck")
            : Task.CompletedTask;
        Add("api", "db").OnStart = _ => throw new InvalidOperationException("boom");

        await Assert.ThrowsAsync<EnvironmentStartupException>(() => _builder.BuildAndStartAsync(Test.Token));

        // Once during failure cleanup and once more when the environment is disposed.
        Assert.Equal(2, database.StopCount);
    }

    [Fact]
    public async Task Cancelling_during_start_cleans_up_and_throws_cancellation()
    {
        var database = Add("db");
        database.BlockStart();
        using var cancellation = new CancellationTokenSource();
        await using var environment = await _builder.BuildAsync(Test.Token);

        var start = environment.StartAsync(cancellation.Token);
        await database.StartEntered.Reached();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);
        Assert.Equal(1, database.StopCount);
        Assert.Equal(EnvironmentState.Failed, environment.State);
    }

    [Fact]
    public async Task Cancelling_during_readiness_cleans_up_and_throws_cancellation()
    {
        var time = new ObservableTimeProvider();
        var interval = TimeSpan.FromSeconds(3);
        var database = Add("db");
        database.Readiness = new ReadinessOptions(interval, TimeSpan.FromMinutes(1));
        database.OnProbe = _ => Task.FromResult(ReadinessResult.NotReady("warming up"));
        using var cancellation = new CancellationTokenSource();
        await using var environment = await _builder.WithTimeProvider(time).BuildAsync(Test.Token);

        var start = environment.StartAsync(cancellation.Token);
        await time.TimerCreated(interval);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);
        Assert.Equal(1, database.StopCount);
    }

    [Fact]
    public async Task Already_cancelled_token_starts_nothing()
    {
        var database = Add("db");
        await using var environment = await _builder.BuildAsync(Test.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => environment.StartAsync(new CancellationToken(canceled: true)));

        Assert.Equal(0, database.StartCount);
        Assert.Equal(EnvironmentState.Created, environment.State);
    }

    [Fact]
    public async Task Startup_timeout_is_distinct_from_cancellation()
    {
        var time = new ObservableTimeProvider();
        var database = Add("db");
        database.BlockStart();
        await using var environment = await _builder
            .WithTimeProvider(time)
            .WithTimeout(TimeSpan.FromSeconds(41))
            .BuildAsync(Test.Token);

        var start = environment.StartAsync(Test.Token);
        await database.StartEntered.Reached();
        time.Advance(TimeSpan.FromSeconds(41));

        var error = await Assert.ThrowsAsync<EnvironmentStartupException>(() => start);
        Assert.True(error.TimedOut);
        Assert.Contains("db", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, database.StopCount);
    }

    [Fact]
    public async Task Start_that_ignores_cancellation_is_abandoned()
    {
        var time = new ObservableTimeProvider();
        var grace = TimeSpan.FromSeconds(13);
        var database = Add("db");
        var never = new Gate();
        database.OnStart = _ => never.Wait;
        using var cancellation = new CancellationTokenSource();
        await using var environment = await _builder
            .WithTimeProvider(time)
            .WithShutdownTimeout(grace)
            .BuildAsync(Test.Token);

        var start = environment.StartAsync(cancellation.Token);
        await database.StartEntered.Reached();
        await cancellation.CancelAsync();
        await time.TimerCreated(grace);
        time.Advance(grace);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);
        Assert.Equal(1, database.StopCount);
        never.Open();
    }

    private static void InterlockedMaximum(ref int location, int value)
    {
        int current;

        while (value > (current = Volatile.Read(ref location)) &&
               Interlocked.CompareExchange(ref location, value, current) != current)
        {
        }
    }
}
