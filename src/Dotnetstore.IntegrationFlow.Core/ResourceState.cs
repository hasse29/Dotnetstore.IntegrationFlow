namespace Dotnetstore.IntegrationFlow;

/// <summary>The lifecycle state of a resource.</summary>
public enum ResourceState
{
    /// <summary>Not started.</summary>
    Created,

    /// <summary>Starting or waiting to become ready.</summary>
    Starting,

    /// <summary>Started and ready.</summary>
    Running,

    /// <summary>Being stopped.</summary>
    Stopping,

    /// <summary>Stopped.</summary>
    Stopped,

    /// <summary>Startup or shutdown failed.</summary>
    Failed,
}
