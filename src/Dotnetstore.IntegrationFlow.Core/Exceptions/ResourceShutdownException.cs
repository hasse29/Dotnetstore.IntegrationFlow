namespace Dotnetstore.IntegrationFlow;

/// <summary>A resource failed to stop.</summary>
public sealed class ResourceShutdownException : IntegrationFlowException
{
    /// <summary>Creates the exception.</summary>
    public ResourceShutdownException(string resourceName, Exception innerException)
        : base($"Resource '{resourceName}' failed to stop: {innerException?.Message}", innerException)
    {
        ResourceName = resourceName;
    }

    /// <summary>The resource that failed.</summary>
    public string ResourceName { get; }
}
