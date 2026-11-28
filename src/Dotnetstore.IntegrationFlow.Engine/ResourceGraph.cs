using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow.Engine;

/// <summary>Creates resources, validates their dependencies and orders them.</summary>
internal static class ResourceGraph
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    /// <returns>The nodes ordered so that every node follows its dependencies.</returns>
    public static IReadOnlyList<ResourceNode> Build(
        IReadOnlyList<(string Name, Func<ResourceContext, IIntegrationResource> Factory)> registrations,
        EnvironmentSettings settings)
    {
        var nodes = new Dictionary<string, ResourceNode>(Names);
        var ordered = new List<ResourceNode>(registrations.Count);

        foreach (var (name, _) in registrations)
        {
            var node = new ResourceNode(new EngineResourceContext(name, settings));

            if (!nodes.TryAdd(name, node))
            {
                throw new ResourceGraphException(
                    $"More than one resource is named '{name}'. Resource names must be unique and are not case-sensitive.");
            }

            ordered.Add(node);
        }

        for (var index = 0; index < registrations.Count; index++)
        {
            Create(ordered[index], registrations[index].Factory);
        }

        foreach (var node in ordered)
        {
            Connect(node, nodes);
        }

        return Sort(ordered);
    }

    private static void Create(ResourceNode node, Func<ResourceContext, IIntegrationResource> factory)
    {
        node.Resource = factory(node.Context)
            ?? throw new ResourceGraphException($"The factory for resource '{node.Name}' returned null.");

        if (!string.Equals(node.Resource.Name, node.Name, StringComparison.Ordinal))
        {
            throw new ResourceGraphException(
                $"Resource '{node.Name}' reports the name '{node.Resource.Name}'. Use ResourceContext.Name.");
        }

        node.Readiness = node.Resource.Readiness
            ?? throw new ResourceGraphException($"Resource '{node.Name}' has no readiness options.");
    }

    private static void Connect(ResourceNode node, Dictionary<string, ResourceNode> nodes)
    {
        var declared = node.Resource.Dependencies
            ?? throw new ResourceGraphException($"Resource '{node.Name}' returned null dependencies.");

        var resolved = new Dictionary<string, IIntegrationResource>(Names);

        foreach (var name in declared)
        {
            if (name is null || !nodes.TryGetValue(name, out var dependency))
            {
                throw new ResourceGraphException(
                    $"Resource '{node.Name}' depends on '{name}', which is not registered.");
            }

            if (resolved.TryAdd(name, dependency.Resource))
            {
                node.Dependencies.Add(dependency);
                dependency.Dependents.Add(node);
            }
        }

        node.Context.SetDependencies(resolved);
    }

    // Depth-first topological sort. The current path is kept so that a cycle can be reported.
    private static List<ResourceNode> Sort(List<ResourceNode> nodes)
    {
        var sorted = new List<ResourceNode>(nodes.Count);
        var visited = new HashSet<ResourceNode>();
        var path = new List<ResourceNode>();

        foreach (var node in nodes)
        {
            Visit(node);
        }

        return sorted;

        void Visit(ResourceNode node)
        {
            if (visited.Contains(node))
            {
                return;
            }

            var cycleStart = path.IndexOf(node);

            if (cycleStart >= 0)
            {
                var cycle = path.Skip(cycleStart).Append(node).Select(item => item.Name);
                throw new ResourceGraphException($"Circular dependency: {string.Join(" -> ", cycle)}.");
            }

            path.Add(node);

            foreach (var dependency in node.Dependencies)
            {
                Visit(dependency);
            }

            path.RemoveAt(path.Count - 1);
            visited.Add(node);
            sorted.Add(node);
        }
    }
}
