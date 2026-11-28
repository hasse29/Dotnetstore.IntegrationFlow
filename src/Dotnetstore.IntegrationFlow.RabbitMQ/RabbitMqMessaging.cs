using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace Dotnetstore.IntegrationFlow.RabbitMQ;

/// <summary>Publishing, observation and topology for a <see cref="RabbitMqResource"/>.</summary>
public sealed class RabbitMqMessaging
{
    internal const string CausationIdHeader = "causation-id";

    private readonly RabbitMqResource _resource;
    private readonly RabbitMqSettings _settings;
    private readonly TimeProvider _timeProvider;

    internal RabbitMqMessaging(RabbitMqResource resource, RabbitMqSettings settings, TimeProvider timeProvider)
    {
        _resource = resource;
        _settings = settings;
        _timeProvider = timeProvider;
    }

    /// <summary>Declares an exchange. Redeclaring with different arguments fails.</summary>
    public Task DeclareExchangeAsync(
        string exchange,
        string type = "topic",
        bool durable = true,
        bool autoDelete = false,
        IDictionary<string, object?>? arguments = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exchange);
        ArgumentException.ThrowIfNullOrWhiteSpace(type);

        return OnChannelAsync(
            $"declare exchange '{exchange}'",
            channel => channel.ExchangeDeclareAsync(
                exchange, type, durable, autoDelete, arguments, cancellationToken: cancellationToken),
            cancellationToken);
    }

    /// <summary>
    /// Declares a queue that is neither exclusive nor deleted automatically. Redeclaring with
    /// different arguments fails.
    /// </summary>
    public Task DeclareQueueAsync(
        string queue,
        bool durable = true,
        IDictionary<string, object?>? arguments = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queue);

        return OnChannelAsync(
            $"declare queue '{queue}'",
            channel => channel.QueueDeclareAsync(
                queue, durable, exclusive: false, autoDelete: false, arguments, cancellationToken: cancellationToken),
            cancellationToken);
    }

    /// <summary>Binds an existing queue to an existing exchange.</summary>
    public Task BindQueueAsync(
        string queue,
        string exchange,
        string routingKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queue);
        ArgumentException.ThrowIfNullOrWhiteSpace(exchange);
        ArgumentNullException.ThrowIfNull(routingKey);

        return OnChannelAsync(
            $"bind queue '{queue}' to exchange '{exchange}'",
            channel => channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: cancellationToken),
            cancellationToken);
    }

    /// <summary>Publishes to the route mapped for the message's type.</summary>
    /// <inheritdoc cref="PublishAsync{T}(T, Action{RabbitMqPublishOptions}, CancellationToken)" />
    public Task PublishAsync<T>(T message, CancellationToken cancellationToken = default)
        where T : notnull =>
        PublishCoreAsync(message, new RabbitMqPublishOptions(), cancellationToken);

    /// <summary>
    /// Publishes a message and waits for the broker to confirm it. Success means that the broker
    /// accepted it and routed it to at least one queue. That queue may be an observer's, and
    /// nothing is known about consumption.
    /// </summary>
    /// <exception cref="InvalidOperationException">No route is mapped or given.</exception>
    /// <exception cref="RabbitMqMessagingException">
    /// The broker rejected the message, no queue is bound for it, or the exchange does not exist.
    /// </exception>
    public Task PublishAsync<T>(
        T message,
        Action<RabbitMqPublishOptions> configure,
        CancellationToken cancellationToken = default)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(configure);

        var options = new RabbitMqPublishOptions();
        configure(options);
        return PublishCoreAsync(message, options, cancellationToken);
    }

    /// <summary>
    /// Starts observing. When this returns, the observer is bound and receives every matching
    /// message published from then on. Open it before the action under test.
    /// </summary>
    /// <remarks>
    /// The observer has its own queue, so it takes nothing away from application queues. The
    /// exchanges must already exist.
    /// </remarks>
    /// <exception cref="RabbitMqMessagingException">An exchange does not exist.</exception>
    public Task<RabbitMqObserver> ObserveAsync(
        Action<RabbitMqObservationBuilder> configure,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var builder = new RabbitMqObservationBuilder(_settings);
        configure(builder);

        if (builder.Bindings.Count == 0)
        {
            throw new InvalidOperationException("An observer needs at least one binding.");
        }

        return RabbitMqObserver.StartAsync(
            _resource.Connection, [.. builder.Bindings], _settings.SerializerOptions, _timeProvider, cancellationToken);
    }

    private async Task PublishCoreAsync<T>(T message, RabbitMqPublishOptions options, CancellationToken cancellationToken)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(message);

        var type = message.GetType();
        var route = options.Exchange is null || options.RoutingKey is null ? _settings.RouteFor(type) : null;
        var exchange = options.Exchange ?? route!.Exchange;
        var routingKey = options.RoutingKey ?? route!.RoutingKey;

        var properties = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = options.MessageId ?? Guid.NewGuid().ToString(),
            Type = type.Name,
            Headers = new Dictionary<string, object?>(options.Headers, StringComparer.Ordinal),
        };

        if (options.CorrelationId is not null)
        {
            properties.CorrelationId = options.CorrelationId;
        }

        if (options.CausationId is not null)
        {
            properties.Headers[CausationIdHeader] = Encoding.UTF8.GetBytes(options.CausationId);
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(message, type, _settings.SerializerOptions);

        // With tracking on, BasicPublishAsync completes when the broker confirms and throws on a
        // negative confirmation or a returned message.
        var channelOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        try
        {
            await using var channel = await _resource.Connection
                .CreateChannelAsync(channelOptions, cancellationToken)
                .ConfigureAwait(false);

            await channel
                .BasicPublishAsync(exchange, routingKey, options.RequireRouting, properties, body, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (PublishException exception) when (exception.IsReturn)
        {
            throw new RabbitMqMessagingException(
                $"No queue received {type.Name} published to exchange '{exchange}' with routing key " +
                $"'{routingKey}'. Bind a queue or an observer first, or set RequireRouting to false.",
                exception);
        }
        catch (Exception exception) when (exception is PublishException or OperationInterruptedException or AlreadyClosedException)
        {
            throw new RabbitMqMessagingException(
                $"Could not publish {type.Name} to exchange '{exchange}': {exception.Message}",
                exception);
        }
    }

    // A channel per operation: a failed operation closes its channel, and channels are not shared.
    private async Task OnChannelAsync(
        string description,
        Func<IChannel, Task> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var channel = await _resource.Connection
                .CreateChannelAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            await operation(channel).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationInterruptedException or AlreadyClosedException)
        {
            throw new RabbitMqMessagingException($"Could not {description}: {exception.Message}", exception);
        }
    }
}
