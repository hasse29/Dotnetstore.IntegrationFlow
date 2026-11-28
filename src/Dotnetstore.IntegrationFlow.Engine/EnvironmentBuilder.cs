using Dotnetstore.IntegrationFlow.Providers;
using Microsoft.Extensions.Logging;

namespace Dotnetstore.IntegrationFlow.Engine;

internal sealed class EnvironmentBuilder : IIntegrationEnvironmentBuilder
{
    // The largest delay supported by .NET timers.
    private static readonly TimeSpan MaximumTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    private readonly List<(string Name, Func<ResourceContext, IIntegrationResource> Factory)> _registrations = [];
    private EnvironmentSettings _settings = new();

    public IIntegrationEnvironmentBuilder WithTimeout(TimeSpan timeout)
    {
        ValidateTimeout(timeout);
        _settings = _settings with { StartupTimeout = timeout };
        return this;
    }

    public IIntegrationEnvironmentBuilder WithShutdownTimeout(TimeSpan timeout)
    {
        ValidateTimeout(timeout);
        _settings = _settings with { ShutdownTimeout = timeout };
        return this;
    }

    public IIntegrationEnvironmentBuilder WithStartupParallelism(int maxDegree)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDegree, 1);
        _settings = _settings with { Parallelism = maxDegree };
        return this;
    }

    public IIntegrationEnvironmentBuilder WithLoggerFactory(ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _settings = _settings with { LoggerFactory = loggerFactory };
        return this;
    }

    public IIntegrationEnvironmentBuilder WithTimeProvider(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _settings = _settings with { TimeProvider = timeProvider };
        return this;
    }

    public IIntegrationEnvironmentBuilder AddResource(
        string name,
        Func<ResourceContext, IIntegrationResource> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(factory);
        _registrations.Add((name, factory));
        return this;
    }

    public Task<IIntegrationEnvironment> BuildAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<IIntegrationEnvironment>(cancellationToken);
        }

        try
        {
            var settings = _settings;
            var nodes = ResourceGraph.Build(_registrations, settings);
            return Task.FromResult<IIntegrationEnvironment>(new DefaultIntegrationEnvironment(nodes, settings));
        }
        catch (Exception exception)
        {
            return Task.FromException<IIntegrationEnvironment>(exception);
        }
    }

    public async Task<IIntegrationEnvironment> BuildAndStartAsync(CancellationToken cancellationToken = default)
    {
        var environment = await BuildAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await environment.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // DisposeAsync logs cleanup errors instead of throwing, so the startup error survives.
            await environment.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        return environment;
    }

    private static void ValidateTimeout(TimeSpan timeout)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(timeout, MaximumTimeout);
    }
}
