using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Logging;

namespace Dotnetstore.IntegrationFlow.Containers;

/// <summary>
/// Starts the Testcontainers resource reaper so that cancellation cannot interrupt it. Compiled into
/// each container provider.
/// </summary>
/// <remarks>
/// The reaper is shared by the whole process. In Testcontainers 4.17.0, cancelling a start between
/// the creation and the start of the reaper container makes every later container start in the
/// process fail with a name conflict.
/// </remarks>
internal static class ResourceReaperGuard
{
    /// <param name="logger">The logger for the reaper.</param>
    /// <param name="cancellationToken">Stops waiting. The reaper keeps starting.</param>
    public static async Task EnsureStartedAsync(ILogger logger, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TestcontainersSettings.ResourceReaperEnabled)
        {
            return;
        }

        // The providers run Linux containers only.
        await ResourceReaper
            .GetAndStartDefaultAsync(
                TestcontainersSettings.OS.DockerEndpointAuthConfig,
                logger,
                isWindowsEngineEnabled: false,
                CancellationToken.None)
            .WaitAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
