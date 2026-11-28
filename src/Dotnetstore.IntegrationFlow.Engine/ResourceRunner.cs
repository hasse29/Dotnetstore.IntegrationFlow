using System.Diagnostics;
using Dotnetstore.IntegrationFlow.Providers;
using Microsoft.Extensions.Logging;

namespace Dotnetstore.IntegrationFlow.Engine;

/// <summary>Starts and stops a set of nodes in dependency order.</summary>
internal sealed class ResourceRunner(IReadOnlyList<ResourceNode> nodes, EnvironmentSettings settings, ILogger logger)
{
    /// <summary>
    /// Starts every node once its dependencies are ready. The first failure cancels
    /// <paramref name="abort"/>. Returns when all starts have finished or been abandoned.
    /// </summary>
    public async Task<StartOutcome> StartAsync(CancellationTokenSource abort)
    {
        var token = abort.Token;
        var failures = new List<ResourceStartupException>();

        // Not disposed: an abandoned start may still release it later.
        var slots = new SemaphoreSlim(settings.Parallelism);
        var starts = new Dictionary<ResourceNode, Task<bool>>(nodes.Count);

        // Nodes are topologically sorted, so each dependency already has a task.
        foreach (var node in nodes)
        {
            var dependencies = node.Dependencies.Select(dependency => starts[dependency]).ToArray();
            starts.Add(node, Task.Run(
                () => StartNodeAsync(node, dependencies, slots, failures, abort),
                CancellationToken.None));
        }

        var all = Task.WhenAll(starts.Values);

        try
        {
            await all.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Wait for in-flight starts so that nothing is still being created during cleanup.
            try
            {
                await all.WaitAsync(settings.ShutdownTimeout, settings.TimeProvider).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                Log.StartupAbandoned(logger, settings.ShutdownTimeout);
            }
        }

        var unfinished = nodes
            .Where(node => node.Context.State != ResourceState.Running)
            .Select(node => node.Name)
            .ToArray();

        lock (failures)
        {
            return new StartOutcome([.. failures], unfinished);
        }
    }

    /// <summary>Stops every node that needs it, dependents first. Never throws.</summary>
    public async Task<IReadOnlyList<ResourceShutdownException>> StopAsync()
    {
        var stops = new Dictionary<ResourceNode, Task<ResourceShutdownException?>>(nodes.Count);

        foreach (var node in nodes.Reverse())
        {
            var dependents = node.Dependents.Select(dependent => stops[dependent]).ToArray();
            stops.Add(node, Task.Run(() => StopNodeAsync(node, dependents)));
        }

        var results = await Task.WhenAll(stops.Values).ConfigureAwait(false);
        return [.. results.OfType<ResourceShutdownException>()];
    }

    private async Task<bool> StartNodeAsync(
        ResourceNode node,
        Task<bool>[] dependencies,
        SemaphoreSlim slots,
        List<ResourceStartupException> failures,
        CancellationTokenSource abort)
    {
        var token = abort.Token;
        var results = await Task.WhenAll(dependencies).ConfigureAwait(false);

        if (results.Contains(false))
        {
            return false;
        }

        try
        {
            await slots.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        Activity? activity = null;

        try
        {
            token.ThrowIfCancellationRequested();

            activity = EngineTelemetry.StartActivity("resource.start", node.Name);
            Log.ResourceStarting(logger, node.Name);
            var started = settings.TimeProvider.GetTimestamp();
            node.NeedsStop = true;
            node.Context.SetState(ResourceState.Starting);

            await node.Resource.StartAsync(token).ConfigureAwait(false);
            await WaitForReadinessAsync(node, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            node.Context.SetState(ResourceState.Running);
            var elapsed = settings.TimeProvider.GetElapsedTime(started);
            Log.ResourceReady(logger, node.Name, elapsed);
            EngineTelemetry.ResourceStarted(node.Name, elapsed);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception exception)
        {
            node.Context.SetState(ResourceState.Failed);
            Log.ResourceStartFailed(logger, exception, node.Name);
            EngineTelemetry.Failed(activity, exception);
            EngineTelemetry.ResourceFailed(node.Name, "start");

            var failure = exception as ReadinessTimeoutException
                ?? new ResourceStartupException(
                    node.Name,
                    $"Resource '{node.Name}' failed to start: {exception.Message}",
                    exception);

            lock (failures)
            {
                failures.Add(failure);
            }

            // If startup is already aborting, this start may have been abandoned and the source disposed.
            if (!token.IsCancellationRequested)
            {
                await abort.CancelAsync().ConfigureAwait(false);
            }

            return false;
        }
        finally
        {
            activity?.Dispose();
            slots.Release();
        }
    }

    private async Task WaitForReadinessAsync(ResourceNode node, CancellationToken cancellationToken)
    {
        var options = node.Readiness;
        var started = settings.TimeProvider.GetTimestamp();
        using var activity = EngineTelemetry.StartActivity("resource.readiness", node.Name);

        using var timeout = new CancellationTokenSource(options.Timeout, settings.TimeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var token = linked.Token;
        ReadinessResult? last = null;

        while (!token.IsCancellationRequested)
        {
            try
            {
                // WaitAsync bounds probes that ignore the token.
                last = await node.Resource.CheckReadinessAsync(token).WaitAsync(token).ConfigureAwait(false);

                if (last.IsReady)
                {
                    EngineTelemetry.ResourceReady(node.Name, settings.TimeProvider.GetElapsedTime(started));
                    return;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                last = ReadinessResult.NotReady(exception.Message, exception);
            }

            try
            {
                await Task.Delay(options.Interval, settings.TimeProvider, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        var failure = new ReadinessTimeoutException(node.Name, options.Timeout, last);
        EngineTelemetry.TimedOut("readiness");
        EngineTelemetry.Failed(activity, failure);
        throw failure;
    }

    private async Task<ResourceShutdownException?> StopNodeAsync(
        ResourceNode node,
        Task<ResourceShutdownException?>[] dependents)
    {
        // A dependent that failed to stop does not prevent this node from stopping.
        await Task.WhenAll(dependents).ConfigureAwait(false);

        if (!node.NeedsStop)
        {
            return null;
        }

        Log.ResourceStopping(logger, node.Name);
        node.Context.SetState(ResourceState.Stopping);
        using var activity = EngineTelemetry.StartActivity("resource.stop", node.Name);

        try
        {
            using var timeout = new CancellationTokenSource(settings.ShutdownTimeout, settings.TimeProvider);
            var token = timeout.Token;

            try
            {
                await Task.Run(() => node.Resource.StopAsync(token), CancellationToken.None)
                    .WaitAsync(token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException exception) when (token.IsCancellationRequested)
            {
                EngineTelemetry.TimedOut("shutdown");
                throw new TimeoutException($"Stop did not finish within {settings.ShutdownTimeout}.", exception);
            }

            node.NeedsStop = false;
            node.Context.SetState(ResourceState.Stopped);
            return null;
        }
        catch (Exception exception)
        {
            node.Context.SetState(ResourceState.Failed);
            Log.ResourceStopFailed(logger, exception, node.Name);
            EngineTelemetry.Failed(activity, exception);
            EngineTelemetry.ResourceFailed(node.Name, "stop");
            return new ResourceShutdownException(node.Name, exception);
        }
    }
}

internal sealed record StartOutcome(
    IReadOnlyList<ResourceStartupException> Failures,
    IReadOnlyList<string> Unfinished);
