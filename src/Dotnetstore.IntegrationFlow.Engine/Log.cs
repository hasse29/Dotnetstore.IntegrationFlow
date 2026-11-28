using Microsoft.Extensions.Logging;

namespace Dotnetstore.IntegrationFlow.Engine;

internal static partial class Log
{
    [LoggerMessage(1, LogLevel.Information, "Starting resource {Resource}")]
    public static partial void ResourceStarting(ILogger logger, string resource);

    [LoggerMessage(2, LogLevel.Information, "Resource {Resource} is ready after {Elapsed}")]
    public static partial void ResourceReady(ILogger logger, string resource, TimeSpan elapsed);

    [LoggerMessage(3, LogLevel.Error, "Resource {Resource} failed to start")]
    public static partial void ResourceStartFailed(ILogger logger, Exception exception, string resource);

    [LoggerMessage(4, LogLevel.Information, "Stopping resource {Resource}")]
    public static partial void ResourceStopping(ILogger logger, string resource);

    [LoggerMessage(5, LogLevel.Error, "Resource {Resource} failed to stop")]
    public static partial void ResourceStopFailed(ILogger logger, Exception exception, string resource);

    [LoggerMessage(6, LogLevel.Warning, "Resource startup did not honor cancellation within {Timeout}; continuing with cleanup")]
    public static partial void StartupAbandoned(ILogger logger, TimeSpan timeout);

    [LoggerMessage(7, LogLevel.Error, "The environment did not stop cleanly during disposal")]
    public static partial void DisposalFailed(ILogger logger, Exception exception);

    [LoggerMessage(8, LogLevel.Error, "Cleanup after cancelled startup failed")]
    public static partial void CancelledStartupCleanupFailed(ILogger logger, Exception exception);
}
