namespace Dotnetstore.IntegrationFlow.Providers;

/// <summary>
/// A resource managed by an environment. Implemented by providers. The environment decides when
/// each member is called; <see cref="IResourceHandle.State"/> should return
/// <see cref="ResourceContext.State"/>.
/// </summary>
public interface IIntegrationResource : IResourceHandle
{
    /// <summary>Names of the resources that must be ready before this one starts.</summary>
    IReadOnlyCollection<string> Dependencies { get; }

    /// <summary>How readiness is polled.</summary>
    ReadinessOptions Readiness { get; }

    /// <summary>Starts the resource. Must honor <paramref name="cancellationToken"/>.</summary>
    Task StartAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Probes once whether the service can actually be used. Do not loop or wait: the environment
    /// polls. An exception counts as "not ready".
    /// </summary>
    Task<ReadinessResult> CheckReadinessAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Stops the resource and releases what it holds. Must be idempotent and safe to call after a
    /// failed or partial start.
    /// </summary>
    Task StopAsync(CancellationToken cancellationToken);
}
