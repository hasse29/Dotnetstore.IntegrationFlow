# Writing a resource

Reference `Dotnetstore.IntegrationFlow.Core` and implement `IIntegrationResource`.

```csharp
using Dotnetstore.IntegrationFlow;
using Dotnetstore.IntegrationFlow.Providers;

public sealed class MarkerFileResource(ResourceContext context, string path) : IIntegrationResource
{
    public string Name => context.Name;

    public ResourceState State => context.State;

    public IReadOnlyCollection<string> Dependencies => [];

    public ReadinessOptions Readiness => ReadinessOptions.Default;

    public Task StartAsync(CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(path, "started", cancellationToken);

    public Task<ReadinessResult> CheckReadinessAsync(CancellationToken cancellationToken) =>
        Task.FromResult(File.Exists(path)
            ? ReadinessResult.Ready
            : ReadinessResult.NotReady($"{path} does not exist yet."));

    public Task StopAsync(CancellationToken cancellationToken)
    {
        File.Delete(path);
        return Task.CompletedTask;
    }
}
```

Register it, usually from an extension method:

```csharp
public static IIntegrationEnvironmentBuilder WithMarkerFile(
    this IIntegrationEnvironmentBuilder builder, string path, string name = "marker") =>
    builder.AddResource(name, context => new MarkerFileResource(context, path));
```

## Rules

- The factory runs during `BuildAsync` and must not perform I/O.
- Return `context.Name` and `context.State`. The environment owns the state.
- `CheckReadinessAsync` probes once. The environment does the polling. An exception means "not ready".
- Probe the service itself. A running process or container does not mean the service can be used.
- `StopAsync` must be idempotent and safe after a failed or partial start.
- Honor cancellation tokens. A start that ignores them is abandoned and may leak.
- Do not put secrets in readiness descriptions or exception messages.
- To use another resource, list its name in `Dependencies` and call `context.GetDependency<T>(name)` from `StartAsync` or later.
