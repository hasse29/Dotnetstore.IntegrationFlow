using Dotnetstore.IntegrationFlow.Containers;
using Dotnetstore.IntegrationFlow.Providers;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace Dotnetstore.IntegrationFlow.RabbitMQ;

/// <summary>A RabbitMQ broker running in a container that the environment owns.</summary>
public sealed class RabbitMqResource : IIntegrationResource
{
    private const int ManagementPort = 15672;

    private readonly ResourceContext _context;
    private readonly RabbitMqSettings _settings;
    private readonly ILogger _logger;

    private RabbitMqContainer? _container;
    private IConnection? _connection;
    private ConnectionFactory? _factory;

    internal RabbitMqResource(ResourceContext context, RabbitMqSettings settings)
    {
        _context = context;
        _settings = settings;
        _logger = context.LoggerFactory.CreateLogger("Dotnetstore.IntegrationFlow.RabbitMQ");
        Messages = new RabbitMqMessaging(this, settings, context.TimeProvider);
    }

    /// <inheritdoc />
    public string Name => _context.Name;

    /// <inheritdoc />
    public ResourceState State => _context.State;

    /// <summary>
    /// The AMQP URI for the broker. It contains the password, so do not log it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The resource is not running.</exception>
    public string ConnectionString
    {
        get
        {
            var endpoint = Running().Endpoint;
            var virtualHost = _settings.VirtualHost == "/"
                ? string.Empty
                : "/" + Uri.EscapeDataString(_settings.VirtualHost);

            return $"amqp://{Uri.EscapeDataString(_settings.Username)}:{Uri.EscapeDataString(_settings.Password)}" +
                $"@{endpoint.HostName}:{endpoint.Port}{virtualHost}";
        }
    }

    /// <summary>The management UI, or <see langword="null"/> if the plugin is not enabled.</summary>
    /// <exception cref="InvalidOperationException">The resource is not running.</exception>
    public Uri? ManagementUri
    {
        get
        {
            var endpoint = Running().Endpoint;

            return _settings.ManagementPlugin
                ? new UriBuilder("http", endpoint.HostName, _container!.GetMappedPublicPort(ManagementPort)).Uri
                : null;
        }
    }

    /// <summary>Publishing, observation and topology.</summary>
    public RabbitMqMessaging Messages { get; }

    IReadOnlyCollection<string> IIntegrationResource.Dependencies => [];

    ReadinessOptions IIntegrationResource.Readiness => _settings.Readiness;

    internal IConnection Connection
    {
        get
        {
            Running();
            return _connection!;
        }
    }

    async Task IIntegrationResource.StartAsync(CancellationToken cancellationToken)
    {
        var builder = new RabbitMqBuilder(_settings.Image)
            .WithUsername(_settings.Username)
            .WithPassword(_settings.Password)
            .WithEnvironment("RABBITMQ_DEFAULT_VHOST", _settings.VirtualHost)
            .WithLogger(_logger);

        if (_settings.ManagementPlugin)
        {
            builder = builder.WithPortBinding(ManagementPort, assignRandomHostPort: true);
        }

        // Assigned before starting so that StopAsync can remove a partially started container.
        _container = builder.Build();
        await ResourceReaperGuard.EnsureStartedAsync(_logger, cancellationToken).ConfigureAwait(false);
        await _container.StartAsync(cancellationToken).ConfigureAwait(false);

        _factory = new ConnectionFactory
        {
            HostName = _container.Hostname,
            Port = _container.GetMappedPublicPort(RabbitMqBuilder.RabbitMqPort),
            UserName = _settings.Username,
            Password = _settings.Password,
            VirtualHost = _settings.VirtualHost,

            // A silently recovered observer could have missed messages. Failing is better.
            AutomaticRecoveryEnabled = false,
        };
    }

    async Task<ReadinessResult> IIntegrationResource.CheckReadinessAsync(CancellationToken cancellationToken)
    {
        var connection = await _factory!.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var channel = await connection
                .CreateChannelAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        // The connection that proved readiness is kept and shared by all messaging operations.
        _connection = connection;
        return ReadinessResult.Ready;
    }

    async Task IIntegrationResource.StopAsync(CancellationToken cancellationToken)
    {
        if (_connection is not null)
        {
            // Closing the connection also ends any observers that were not disposed.
            await _connection.DisposeAsync().ConfigureAwait(false);
            _connection = null;
        }

        if (_container is not null)
        {
            await _container.DisposeAsync().ConfigureAwait(false);
            _container = null;
        }

        _factory = null;
    }

    private ConnectionFactory Running() =>
        State == ResourceState.Running && _factory is { } factory
            ? factory
            : throw new InvalidOperationException(
                $"RabbitMQ resource '{Name}' is {State}. It can be used while it is Running.");

}
