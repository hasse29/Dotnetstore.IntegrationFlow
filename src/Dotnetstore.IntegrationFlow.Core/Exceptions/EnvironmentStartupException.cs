namespace Dotnetstore.IntegrationFlow;

/// <summary>An environment failed to start. Started resources have been cleaned up.</summary>
public sealed class EnvironmentStartupException : IntegrationFlowException
{
    /// <summary>Creates the exception.</summary>
    public EnvironmentStartupException(
        string message,
        IReadOnlyList<ResourceStartupException> failures,
        IReadOnlyList<ResourceShutdownException> cleanupErrors,
        bool timedOut)
        : base(message, failures is [var first, ..] ? first : null)
    {
        Failures = failures;
        CleanupErrors = cleanupErrors;
        TimedOut = timedOut;
    }

    /// <summary>The resources that failed, in the order the failures occurred.</summary>
    public IReadOnlyList<ResourceStartupException> Failures { get; }

    /// <summary>Resources that could not be cleaned up afterwards.</summary>
    public IReadOnlyList<ResourceShutdownException> CleanupErrors { get; }

    /// <summary>Whether the environment's startup timeout elapsed.</summary>
    public bool TimedOut { get; }
}
