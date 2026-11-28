using Dotnetstore.IntegrationFlow.Providers;
using Microsoft.Extensions.Logging;

namespace Dotnetstore.IntegrationFlow;

/// <summary>
/// Configures an <see cref="IIntegrationEnvironment"/>. Providers add their resources through
/// extension methods on this interface.
/// </summary>
public interface IIntegrationEnvironmentBuilder
{
    /// <summary>Sets the time allowed for the whole environment to start. Default: 2 minutes.</summary>
    IIntegrationEnvironmentBuilder WithTimeout(TimeSpan timeout);

    /// <summary>Sets the time allowed for each resource to stop. Default: 1 minute.</summary>
    IIntegrationEnvironmentBuilder WithShutdownTimeout(TimeSpan timeout);

    /// <summary>Sets how many resources may be starting at the same time. Default: 4.</summary>
    IIntegrationEnvironmentBuilder WithStartupParallelism(int maxDegree);

    /// <summary>Sets the logger factory. Nothing is logged by default.</summary>
    IIntegrationEnvironmentBuilder WithLoggerFactory(ILoggerFactory loggerFactory);

    /// <summary>Sets the time provider used for timeouts and polling.</summary>
    IIntegrationEnvironmentBuilder WithTimeProvider(TimeProvider timeProvider);

    /// <summary>Registers a resource.</summary>
    /// <param name="name">A name that is unique within the environment.</param>
    /// <param name="factory">
    /// Creates the resource. It runs during <see cref="BuildAsync"/> and must not perform I/O.
    /// The resource's <see cref="IResourceHandle.Name"/> must equal <paramref name="name"/>.
    /// </param>
    IIntegrationEnvironmentBuilder AddResource(
        string name,
        Func<ResourceContext, IIntegrationResource> factory);

    /// <summary>Creates the resources and validates the dependency graph. Starts nothing.</summary>
    /// <exception cref="ResourceGraphException">The resources or their dependencies are invalid.</exception>
    Task<IIntegrationEnvironment> BuildAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Builds and starts an environment. If startup fails, the environment is disposed before the
    /// exception is thrown. On success the caller owns the environment and must dispose it.
    /// </summary>
    Task<IIntegrationEnvironment> BuildAndStartAsync(CancellationToken cancellationToken = default);
}
