using Xunit;

namespace Dotnetstore.IntegrationFlow.Testing.Xunit;

/// <summary>
/// An xUnit fixture that owns an integration environment. Derive from it and use it as a class,
/// collection or assembly fixture; it is started once and disposed with that scope.
/// </summary>
public abstract class IntegrationEnvironmentFixture : IAsyncLifetime
{
    private IIntegrationEnvironment? _environment;

    /// <summary>The running environment.</summary>
    /// <exception cref="InvalidOperationException">The fixture has not been initialized.</exception>
    public IIntegrationEnvironment Environment =>
        _environment ?? throw new InvalidOperationException("The environment is available after InitializeAsync.");

    /// <summary>Builds and starts the environment, then calls <see cref="OnStartedAsync"/>.</summary>
    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = IntegrationEnvironment.CreateBuilder();
        Configure(builder);
        _environment = await builder.BuildAndStartAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await OnStartedAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            // Not left to xUnit, so that nothing leaks when initialization fails half-way.
            try
            {
                await DisposeAsync().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Reported together with the failure that caused the cleanup.
            catch (Exception cleanupFailure)
#pragma warning restore CA1031
            {
                throw new AggregateException(
                    "The fixture failed to initialize, and cleaning up failed too.", failure, cleanupFailure);
            }

            throw;
        }
    }

    /// <summary>Calls <see cref="OnStoppingAsync"/>, then disposes the environment.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_environment is not { } environment)
        {
            return;
        }

        try
        {
            await OnStoppingAsync().ConfigureAwait(false);
        }
        finally
        {
            _environment = null;
            await environment.DisposeAsync().ConfigureAwait(false);
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>Adds the resources and settings of the environment.</summary>
    protected abstract void Configure(IIntegrationEnvironmentBuilder builder);

    /// <summary>
    /// Runs once the environment is ready, for example to apply migrations or start the application
    /// under test.
    /// </summary>
    protected virtual ValueTask OnStartedAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <summary>
    /// Runs before the environment is disposed. Release what <see cref="OnStartedAsync"/> created; it
    /// may have completed only partly.
    /// </summary>
    protected virtual ValueTask OnStoppingAsync() => ValueTask.CompletedTask;
}
