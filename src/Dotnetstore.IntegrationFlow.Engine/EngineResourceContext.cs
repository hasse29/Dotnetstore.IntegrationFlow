using Dotnetstore.IntegrationFlow.Providers;
using Microsoft.Extensions.Logging;

namespace Dotnetstore.IntegrationFlow.Engine;

internal sealed class EngineResourceContext(string name, EnvironmentSettings settings) : ResourceContext
{
    private volatile ResourceState _state = ResourceState.Created;
    private Dictionary<string, IIntegrationResource>? _dependencies;

    public override string Name { get; } = name;

    public override ResourceState State => _state;

    public override ILoggerFactory LoggerFactory => settings.LoggerFactory;

    public override TimeProvider TimeProvider => settings.TimeProvider;

    public void SetState(ResourceState state) => _state = state;

    public void SetDependencies(Dictionary<string, IIntegrationResource> dependencies) =>
        _dependencies = dependencies;

    public override T GetDependency<T>(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (_dependencies is null)
        {
            throw new InvalidOperationException(
                $"Resource '{Name}' cannot access dependencies while the environment is being built. " +
                "Call GetDependency from StartAsync or later.");
        }

        if (!_dependencies.TryGetValue(name, out var dependency))
        {
            throw new InvalidOperationException(
                $"'{name}' is not a declared dependency of resource '{Name}'. Add it to Dependencies.");
        }

        return dependency is T typed
            ? typed
            : throw new InvalidOperationException(
                $"Dependency '{name}' of resource '{Name}' is a {dependency.GetType().Name}, not a {typeof(T).Name}.");
    }
}
