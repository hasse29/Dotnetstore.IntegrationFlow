using Dotnetstore.IntegrationFlow.Engine;

namespace Dotnetstore.IntegrationFlow;

/// <summary>The entry point for creating integration environments.</summary>
public static class IntegrationEnvironment
{
    /// <summary>Creates a new environment builder.</summary>
    public static IIntegrationEnvironmentBuilder CreateBuilder() => new EnvironmentBuilder();
}
