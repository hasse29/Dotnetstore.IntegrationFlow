namespace Dotnetstore.IntegrationFlow;

/// <summary>One or more resources failed to stop.</summary>
public sealed class EnvironmentShutdownException : IntegrationFlowException
{
    /// <summary>Creates the exception.</summary>
    public EnvironmentShutdownException(IReadOnlyList<ResourceShutdownException> failures)
        : base(
            "The environment did not stop cleanly: " +
            string.Join(" ", (failures ?? []).Select(failure => failure.Message)),
            failures is [var first, ..] ? first : null)
    {
        Failures = failures ?? [];
    }

    /// <summary>The resources that failed to stop.</summary>
    public IReadOnlyList<ResourceShutdownException> Failures { get; }
}
