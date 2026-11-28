namespace Dotnetstore.IntegrationFlow;

/// <summary>The registered resources or their dependencies are invalid.</summary>
public sealed class ResourceGraphException(string message) : IntegrationFlowException(message);
