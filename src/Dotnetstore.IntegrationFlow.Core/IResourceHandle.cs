namespace Dotnetstore.IntegrationFlow;

/// <summary>
/// Access to a resource owned by an <see cref="IIntegrationEnvironment"/>.
/// The environment owns the resource: do not stop or dispose it yourself.
/// </summary>
public interface IResourceHandle
{
    /// <summary>The name of the resource, unique within its environment.</summary>
    string Name { get; }

    /// <summary>The current lifecycle state.</summary>
    ResourceState State { get; }
}
