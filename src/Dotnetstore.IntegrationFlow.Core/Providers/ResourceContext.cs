using Microsoft.Extensions.Logging;

namespace Dotnetstore.IntegrationFlow.Providers;

/// <summary>Services that an environment supplies to a resource. Implemented by the environment.</summary>
public abstract class ResourceContext
{
    /// <summary>The name the resource was registered with.</summary>
    public abstract string Name { get; }

    /// <summary>The lifecycle state, maintained by the environment.</summary>
    public abstract ResourceState State { get; }

    /// <summary>The environment's logger factory.</summary>
    public abstract ILoggerFactory LoggerFactory { get; }

    /// <summary>The environment's time provider.</summary>
    public abstract TimeProvider TimeProvider { get; }

    /// <summary>
    /// Gets a declared dependency. Available from <see cref="IIntegrationResource.StartAsync"/>
    /// onwards, when the dependency is ready.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The environment is still being built, the name is not a declared dependency, or the
    /// dependency is not a <typeparamref name="T"/>.
    /// </exception>
    public abstract T GetDependency<T>(string name)
        where T : IResourceHandle;
}
