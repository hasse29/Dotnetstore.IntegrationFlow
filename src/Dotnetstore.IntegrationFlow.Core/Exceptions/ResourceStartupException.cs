namespace Dotnetstore.IntegrationFlow;

/// <summary>A resource failed to start or to become ready.</summary>
public class ResourceStartupException : IntegrationFlowException
{
    /// <summary>Creates the exception.</summary>
    public ResourceStartupException(string resourceName, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ResourceName = resourceName;
    }

    /// <summary>The resource that failed.</summary>
    public string ResourceName { get; }
}
