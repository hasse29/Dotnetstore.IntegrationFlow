namespace Dotnetstore.IntegrationFlow.Engine.Tests;

/// <summary>One test or more for each cell of the lifecycle table in the implementation plan.</summary>
public class LifecycleTests
{
    private readonly IIntegrationEnvironmentBuilder _builder = IntegrationEnvironment.CreateBuilder();
    private readonly FakeResource _resource;

    public LifecycleTests() => _resource = new FakeResource("db").Register(_builder);

    private Task<IIntegrationEnvironment> BuildAsync() => _builder.BuildAsync(Test.Token);

    [Fact]
    public async Task Created_stop_moves_to_stopped_without_touching_resources()
    {
        await using var environment = await BuildAsync();

        await environment.StopAsync(Test.Token);

        Assert.Equal(EnvironmentState.Stopped, environment.State);
        Assert.Equal(0, _resource.StopCount);
    }

    [Fact]
    public async Task Created_wait_throws()
    {
        await using var environment = await BuildAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => environment.WaitUntilReadyAsync(Test.Token));
    }

    [Fact]
    public async Task Starting_second_start_throws_and_wait_completes_with_it()
    {
        var release = _resource.BlockStart();
        await using var environment = await BuildAsync();
        var start = environment.StartAsync(Test.Token);
        await _resource.StartEntered.Reached();

        await Assert.ThrowsAsync<InvalidOperationException>(() => environment.StartAsync(Test.Token));
        var wait = environment.WaitUntilReadyAsync(Test.Token);
        Assert.False(wait.IsCompleted);

        release.Open();
        await start;
        await wait;
        Assert.Equal(1, _resource.StartCount);
    }

    [Fact]
    public async Task Cancelling_a_wait_does_not_cancel_startup()
    {
        var release = _resource.BlockStart();
        await using var environment = await BuildAsync();
        var start = environment.StartAsync(Test.Token);
        await _resource.StartEntered.Reached();
        using var cancellation = new CancellationTokenSource();

        var wait = environment.WaitUntilReadyAsync(cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        release.Open();
        await start;
        Assert.Equal(EnvironmentState.Running, environment.State);
    }

    [Fact]
    public async Task Starting_stop_cancels_startup_and_cleans_up()
    {
        _resource.BlockStart();
        await using var environment = await BuildAsync();
        var start = environment.StartAsync(Test.Token);
        await _resource.StartEntered.Reached();

        await environment.StopAsync(Test.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);
        Assert.Equal(EnvironmentState.Stopped, environment.State);
        Assert.Equal(1, _resource.StopCount);
    }

    [Fact]
    public async Task Running_start_is_a_no_op_and_wait_returns()
    {
        await using var environment = await BuildAsync();
        await environment.StartAsync(Test.Token);

        await environment.StartAsync(Test.Token);
        await environment.WaitUntilReadyAsync(Test.Token);

        Assert.Equal(1, _resource.StartCount);
    }

    [Fact]
    public async Task Stopping_concurrent_stops_share_one_teardown()
    {
        var release = _resource.BlockStop();
        await using var environment = await BuildAsync();
        await environment.StartAsync(Test.Token);

        var first = environment.StopAsync(Test.Token);
        await _resource.StopEntered.Reached();
        var second = environment.StopAsync(Test.Token);

        Assert.False(second.IsCompleted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => environment.StartAsync(Test.Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => environment.WaitUntilReadyAsync(Test.Token));

        release.Open();
        await first;
        await second;
        Assert.Equal(1, _resource.StopCount);
    }

    [Fact]
    public async Task Cancelling_stop_abandons_the_wait_but_not_the_teardown()
    {
        var release = _resource.BlockStop();
        await using var environment = await BuildAsync();
        await environment.StartAsync(Test.Token);
        using var cancellation = new CancellationTokenSource();

        var stop = environment.StopAsync(cancellation.Token);
        await _resource.StopEntered.Reached();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stop);
        Assert.Equal(EnvironmentState.Stopping, environment.State);

        release.Open();
        await environment.StopAsync(Test.Token);
        Assert.Equal(EnvironmentState.Stopped, environment.State);
    }

    [Fact]
    public async Task Stopped_stop_is_a_no_op_and_start_and_wait_throw()
    {
        await using var environment = await BuildAsync();
        await environment.StartAsync(Test.Token);
        await environment.StopAsync(Test.Token);

        await environment.StopAsync(Test.Token);

        Assert.Equal(1, _resource.StopCount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => environment.StartAsync(Test.Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => environment.WaitUntilReadyAsync(Test.Token));
    }

    [Fact]
    public async Task Failed_start_and_wait_throw_and_stop_is_a_no_op_when_clean()
    {
        _resource.OnStart = _ => throw new InvalidOperationException("boom");
        await using var environment = await BuildAsync();
        await Assert.ThrowsAsync<EnvironmentStartupException>(() => environment.StartAsync(Test.Token));

        await environment.StopAsync(Test.Token);

        Assert.Equal(EnvironmentState.Failed, environment.State);
        Assert.Equal(1, _resource.StopCount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => environment.StartAsync(Test.Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => environment.WaitUntilReadyAsync(Test.Token));
    }

    [Fact]
    public async Task Stop_failure_is_thrown_and_can_be_retried()
    {
        var dependent = new FakeResource("api", "db").Register(_builder);
        dependent.OnStop = _ => dependent.StopCount == 1
            ? throw new InvalidOperationException("stuck")
            : Task.CompletedTask;
        await using var environment = await BuildAsync();
        await environment.StartAsync(Test.Token);

        var error = await Assert.ThrowsAsync<EnvironmentShutdownException>(
            () => environment.StopAsync(Test.Token));

        Assert.Equal("api", Assert.Single(error.Failures).ResourceName);
        Assert.Equal(1, _resource.StopCount);
        Assert.Equal(EnvironmentState.Failed, environment.State);

        await environment.StopAsync(Test.Token);

        Assert.Equal(2, dependent.StopCount);
        Assert.Equal(1, _resource.StopCount);
        Assert.Equal(EnvironmentState.Stopped, environment.State);
    }

    [Fact]
    public async Task Stop_that_hangs_times_out_and_dependencies_still_stop()
    {
        var time = new ObservableTimeProvider();
        var timeout = TimeSpan.FromSeconds(19);
        var dependent = new FakeResource("api", "db").Register(_builder);
        var never = new Gate();
        dependent.OnStop = _ => never.Wait;
        await using var environment = await _builder
            .WithTimeProvider(time)
            .WithShutdownTimeout(timeout)
            .BuildAsync(Test.Token);
        await environment.StartAsync(Test.Token);

        var stop = environment.StopAsync(Test.Token);
        await dependent.StopEntered.Reached();
        await time.TimerCreated(timeout);
        time.Advance(timeout);

        var error = await Assert.ThrowsAsync<EnvironmentShutdownException>(() => stop);
        Assert.IsType<TimeoutException>(Assert.Single(error.Failures).InnerException);
        Assert.Equal(1, _resource.StopCount);
        never.Open();
    }

    [Fact]
    public async Task Dispose_stops_once_and_is_idempotent()
    {
        var environment = await BuildAsync();
        await environment.StartAsync(Test.Token);

        await environment.DisposeAsync();
        await environment.DisposeAsync();

        Assert.Equal(1, _resource.StopCount);
        Assert.Equal(EnvironmentState.Stopped, environment.State);
    }

    [Fact]
    public async Task Dispose_does_not_throw_cleanup_errors()
    {
        _resource.OnStop = _ => throw new InvalidOperationException("stuck");
        var environment = await BuildAsync();
        await environment.StartAsync(Test.Token);

        await environment.DisposeAsync();

        Assert.Equal(EnvironmentState.Failed, environment.State);
    }
}
