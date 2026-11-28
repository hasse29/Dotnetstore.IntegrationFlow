namespace Dotnetstore.IntegrationFlow;

/// <summary>The lifecycle state of an <see cref="IIntegrationEnvironment"/>.</summary>
public enum EnvironmentState
{
    /// <summary>Built but not started.</summary>
    Created,

    /// <summary>Resources are starting or becoming ready.</summary>
    Starting,

    /// <summary>All resources are started and ready.</summary>
    Running,

    /// <summary>Resources are being stopped.</summary>
    Stopping,

    /// <summary>The environment has been stopped. It cannot be restarted.</summary>
    Stopped,

    /// <summary>Startup or cleanup failed.</summary>
    Failed,
}
