using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow.Engine;

/// <summary>The engine's view of one resource. The engine is the only writer of its state.</summary>
internal sealed class ResourceNode(EngineResourceContext context)
{
    private volatile bool _needsStop;

    public EngineResourceContext Context { get; } = context;

    public string Name => Context.Name;

    public IIntegrationResource Resource { get; set; } = null!;

    public ReadinessOptions Readiness { get; set; } = ReadinessOptions.Default;

    public List<ResourceNode> Dependencies { get; } = [];

    public List<ResourceNode> Dependents { get; } = [];

    /// <summary>Set once a start has been attempted and cleared after a successful stop.</summary>
    public bool NeedsStop
    {
        get => _needsStop;
        set => _needsStop = value;
    }
}
