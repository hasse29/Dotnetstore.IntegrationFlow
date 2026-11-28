using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow;

/// <summary>A resource started but did not become ready in time.</summary>
public sealed class ReadinessTimeoutException : ResourceStartupException
{
    /// <summary>Creates the exception.</summary>
    public ReadinessTimeoutException(string resourceName, TimeSpan timeout, ReadinessResult? lastResult)
        : base(resourceName, CreateMessage(resourceName, timeout, lastResult), lastResult?.Error)
    {
        Timeout = timeout;
        LastResult = lastResult;
    }

    /// <summary>The readiness timeout that elapsed.</summary>
    public TimeSpan Timeout { get; }

    /// <summary>The last completed probe, or <see langword="null"/> if no probe completed.</summary>
    public ReadinessResult? LastResult { get; }

    private static string CreateMessage(string resourceName, TimeSpan timeout, ReadinessResult? lastResult)
    {
        var detail = lastResult switch
        {
            null => "No readiness probe completed.",
            { Description: { } description } => $"Last probe: {description}",
            _ => "The last probe reported not ready without a description.",
        };

        return $"Resource '{resourceName}' did not become ready within {timeout}. {detail}";
    }
}
