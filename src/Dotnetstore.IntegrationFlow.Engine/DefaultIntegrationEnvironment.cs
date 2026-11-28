using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Dotnetstore.IntegrationFlow.Engine;

/// <summary>
/// The environment state machine. <see cref="_gate"/> guards state transitions and the in-flight
/// start and stop tasks; no resource code runs while it is held.
/// </summary>
internal sealed class DefaultIntegrationEnvironment : IIntegrationEnvironment
{
    private readonly Lock _gate = new();
    private readonly IReadOnlyList<ResourceNode> _nodes;
    private readonly EnvironmentSettings _settings;
    private readonly ILogger _logger;
    private readonly ResourceRunner _runner;

    // Never disposed: it has no timer, and StopAsync may be called at any time.
    private readonly CancellationTokenSource _stopRequested = new();

    private volatile EnvironmentState _state = EnvironmentState.Created;
    private TaskCompletionSource? _start;
    private TaskCompletionSource? _stop;

    public DefaultIntegrationEnvironment(IReadOnlyList<ResourceNode> nodes, EnvironmentSettings settings)
    {
        _nodes = nodes;
        _settings = settings;
        _logger = settings.LoggerFactory.CreateLogger("Dotnetstore.IntegrationFlow.Environment");
        _runner = new ResourceRunner(nodes, settings, _logger);
        Resources = Array.AsReadOnly(nodes.Select(node => (IResourceHandle)node.Resource).ToArray());
    }

    public EnvironmentState State => _state;

    public IReadOnlyCollection<IResourceHandle> Resources { get; }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        TaskCompletionSource start;

        lock (_gate)
        {
            switch (_state)
            {
                case EnvironmentState.Running:
                    return Task.CompletedTask;
                case EnvironmentState.Created:
                    break;
                default:
                    return Task.FromException(new InvalidOperationException(
                        $"The environment cannot be started while it is {_state}. Environments are single-use."));
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled(cancellationToken);
            }

            _state = EnvironmentState.Starting;
            start = _start = NewCompletion();
        }

        _ = CompleteAsync(start, () => RunStartAsync(cancellationToken));
        return start.Task;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        TaskCompletionSource stop;
        Task? start;
        bool cancelStart;

        lock (_gate)
        {
            switch (_state)
            {
                case EnvironmentState.Created:
                    _state = EnvironmentState.Stopped;
                    return Task.CompletedTask;
                case EnvironmentState.Stopped:
                    return Task.CompletedTask;
                case EnvironmentState.Stopping:
                    return _stop!.Task.WaitAsync(cancellationToken);
                case EnvironmentState.Failed when !_nodes.Any(node => node.NeedsStop):
                    return Task.CompletedTask;
            }

            cancelStart = _state == EnvironmentState.Starting;
            start = _start?.Task;
            _state = EnvironmentState.Stopping;
            stop = _stop = NewCompletion();
        }

        _ = CompleteAsync(stop, () => RunStopAsync(start, cancelStart));
        return stop.Task.WaitAsync(cancellationToken);
    }

    public Task WaitUntilReadyAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled(cancellationToken);
            }

            return _state switch
            {
                EnvironmentState.Running => Task.CompletedTask,
                EnvironmentState.Starting => _start!.Task.WaitAsync(cancellationToken),
                _ => Task.FromException(new InvalidOperationException(
                    $"The environment is {_state}. WaitUntilReadyAsync does not start it.")),
            };
        }
    }

    public T GetResource<T>()
        where T : IResourceHandle
    {
        var matches = Resources.OfType<T>().ToArray();

        return matches.Length switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException($"The environment has no resource of type {typeof(T).Name}."),
            _ => throw new InvalidOperationException(
                $"The environment has several resources of type {typeof(T).Name}: " +
                $"{string.Join(", ", matches.Select(match => match.Name))}. Request one by name."),
        };
    }

    public T GetResource<T>(string name)
        where T : IResourceHandle
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var node = _nodes.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"The environment has no resource named '{name}'.");

        return node.Resource is T typed
            ? typed
            : throw new InvalidOperationException(
                $"Resource '{name}' is a {node.Resource.GetType().Name}, not a {typeof(T).Name}.");
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await StopAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // Throwing here would hide the error that made the caller leave its scope.
            Log.DisposalFailed(_logger, exception);
        }
    }

    private static TaskCompletionSource NewCompletion()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // The caller may have stopped waiting; do not report the error as unobserved.
        _ = completion.Task.ContinueWith(
            task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        return completion;
    }

    private static async Task CompleteAsync(TaskCompletionSource completion, Func<Task> operation)
    {
        try
        {
            await operation().ConfigureAwait(false);
            completion.SetResult();
        }
        catch (OperationCanceledException exception)
        {
            completion.SetCanceled(exception.CancellationToken);
        }
        catch (Exception exception)
        {
            completion.SetException(exception);
        }
    }

    private async Task RunStartAsync(CancellationToken callerToken)
    {
        using var timeout = new CancellationTokenSource(_settings.StartupTimeout, _settings.TimeProvider);
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(
            callerToken,
            timeout.Token,
            _stopRequested.Token);

        // Resource activities started below become children of this one.
        using var activity = EngineTelemetry.StartActivity("environment.start");
        var started = _settings.TimeProvider.GetTimestamp();
        var outcome = await _runner.StartAsync(abort).ConfigureAwait(false);
        var succeeded = false;

        lock (_gate)
        {
            if (_state == EnvironmentState.Starting && outcome is { Failures.Count: 0, Unfinished.Count: 0 })
            {
                _state = EnvironmentState.Running;
                succeeded = true;
            }
        }

        var result = succeeded ? "success"
            : outcome.Failures.Count > 0 ? "failed"
            : callerToken.IsCancellationRequested || _stopRequested.IsCancellationRequested ? "cancelled"
            : "timeout";
        EngineTelemetry.EnvironmentStarted(_settings.TimeProvider.GetElapsedTime(started), result);

        if (succeeded)
        {
            return;
        }

        if (result == "timeout")
        {
            EngineTelemetry.TimedOut("startup");
        }

        if (result != "cancelled")
        {
            activity?.SetStatus(ActivityStatusCode.Error);
        }

        // Cleanup uses its own timeouts, never the token that may already be cancelled.
        var cleanupErrors = await _runner.StopAsync().ConfigureAwait(false);
        bool stopWasRequested;

        lock (_gate)
        {
            // If StopAsync was called, it owns the final state.
            stopWasRequested = _state != EnvironmentState.Starting;

            if (!stopWasRequested)
            {
                _state = EnvironmentState.Failed;
            }
        }

        if (outcome.Failures.Count > 0)
        {
            var message = "The environment failed to start. " +
                string.Join(" ", outcome.Failures.Select(failure => failure.Message));
            throw new EnvironmentStartupException(message, outcome.Failures, cleanupErrors, timedOut: false);
        }

        // The remaining outcomes cannot carry cleanup errors in every case, so log them.
        foreach (var error in cleanupErrors)
        {
            Log.CancelledStartupCleanupFailed(_logger, error);
        }

        if (stopWasRequested)
        {
            throw new OperationCanceledException(
                "Startup was cancelled because StopAsync was called.",
                _stopRequested.Token);
        }

        callerToken.ThrowIfCancellationRequested();

        throw new EnvironmentStartupException(
            $"The environment did not start within {_settings.StartupTimeout}. " +
            $"Not ready: {string.Join(", ", outcome.Unfinished)}.",
            [],
            cleanupErrors,
            timedOut: true);
    }

    private async Task RunStopAsync(Task? start, bool cancelStart)
    {
        if (cancelStart)
        {
            await _stopRequested.CancelAsync().ConfigureAwait(false);
        }

        if (start is not null)
        {
            // The start error belongs to the StartAsync caller.
            await start.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        using var activity = EngineTelemetry.StartActivity("environment.stop");
        var errors = await _runner.StopAsync().ConfigureAwait(false);

        if (errors.Count > 0)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
        }

        lock (_gate)
        {
            _state = errors.Count == 0 ? EnvironmentState.Stopped : EnvironmentState.Failed;
        }

        if (errors.Count > 0)
        {
            throw new EnvironmentShutdownException(errors);
        }
    }
}
