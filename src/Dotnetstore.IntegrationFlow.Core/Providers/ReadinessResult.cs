namespace Dotnetstore.IntegrationFlow.Providers;

/// <summary>The outcome of one readiness probe.</summary>
/// <param name="IsReady">Whether the service can be used.</param>
/// <param name="Description">Why it is not ready. Must not contain secrets.</param>
/// <param name="Error">The error observed by the probe, if any.</param>
public sealed record ReadinessResult(bool IsReady, string? Description = null, Exception? Error = null)
{
    /// <summary>A successful result.</summary>
    public static ReadinessResult Ready { get; } = new(true);

    /// <summary>Creates an unsuccessful result.</summary>
    public static ReadinessResult NotReady(string description, Exception? error = null) =>
        new(false, description, error);
}
