namespace Dotnetstore.IntegrationFlow;

/// <summary>
/// A set of resources with a shared lifecycle. The environment is single-use: once stopped or
/// failed it cannot be started again.
/// </summary>
public interface IIntegrationEnvironment : IAsyncDisposable
{
    /// <summary>The current lifecycle state.</summary>
    EnvironmentState State { get; }

    /// <summary>All resources in the environment.</summary>
    IReadOnlyCollection<IResourceHandle> Resources { get; }

    /// <summary>
    /// Starts all resources in dependency order and completes when every one is ready.
    /// Does nothing if the environment is already running.
    /// </summary>
    /// <param name="cancellationToken">Cancels startup. Started resources are cleaned up.</param>
    /// <exception cref="EnvironmentStartupException">A resource failed or startup timed out.</exception>
    /// <exception cref="OperationCanceledException">
    /// The token was cancelled, or <see cref="StopAsync"/> was called during startup.
    /// </exception>
    /// <exception cref="InvalidOperationException">The state does not allow starting.</exception>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops resources in reverse dependency order. Safe to call repeatedly. Calling it during
    /// startup cancels startup.
    /// </summary>
    /// <param name="cancellationToken">
    /// Abandons the wait only. Teardown continues so that resources are not leaked.
    /// </param>
    /// <exception cref="EnvironmentShutdownException">One or more resources failed to stop.</exception>
    Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>Waits for a startup that is already in progress. Does not initiate startup.</summary>
    /// <param name="cancellationToken">Cancels the wait, not the startup.</param>
    /// <exception cref="InvalidOperationException">The environment is not starting or running.</exception>
    Task WaitUntilReadyAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets the only resource assignable to <typeparamref name="T"/>.</summary>
    /// <exception cref="InvalidOperationException">There is no such resource, or more than one.</exception>
    T GetResource<T>()
        where T : IResourceHandle;

    /// <summary>Gets a resource by name. Names are not case-sensitive.</summary>
    /// <exception cref="InvalidOperationException">
    /// No resource has that name, or it is not a <typeparamref name="T"/>.
    /// </exception>
    T GetResource<T>(string name)
        where T : IResourceHandle;
}
