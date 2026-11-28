using System.Text;
using System.Text.Json;
using Dotnetstore.IntegrationFlow.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace Dotnetstore.IntegrationFlow.RabbitMQ;

/// <summary>
/// Records the messages routed to its own queue. Dispose it to stop observing; what was recorded
/// stays readable.
/// </summary>
public sealed class RabbitMqObserver : IMessageLog, IAsyncDisposable
{
    private readonly MessageLog _log = new(ObservationFailed);

    internal static Exception ObservationFailed(Exception failure) => new RabbitMqMessagingException(
        $"Observation stopped, so messages may have been missed: {failure.Message}", failure);
    private readonly IChannel _channel;
    private readonly IReadOnlyList<ObserverBinding> _bindings;
    private readonly JsonSerializerOptions _serializerOptions;
    private readonly TimeProvider _timeProvider;

    private RabbitMqObserver(
        IChannel channel,
        IReadOnlyList<ObserverBinding> bindings,
        JsonSerializerOptions serializerOptions,
        TimeProvider timeProvider)
    {
        _channel = channel;
        _bindings = bindings;
        _serializerOptions = serializerOptions;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public IReadOnlyList<ObservedMessage> Messages => _log.Messages;

    /// <inheritdoc />
    public IAsyncEnumerable<ObservedMessage> ReadAllAsync(CancellationToken cancellationToken = default) =>
        _log.ReadAllAsync(cancellationToken);

    /// <summary>Stops observing and removes the observer's queue.</summary>
    public async ValueTask DisposeAsync()
    {
        // Completed first, so that closing the channel is not reported as a failure.
        _log.Complete();
        await _channel.DisposeAsync().ConfigureAwait(false);
    }

    internal static async Task<RabbitMqObserver> StartAsync(
        IConnection connection,
        IReadOnlyList<ObserverBinding> bindings,
        JsonSerializerOptions serializerOptions,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var observer = new RabbitMqObserver(channel, bindings, serializerOptions, timeProvider);

        try
        {
            await observer.SubscribeAsync(cancellationToken).ConfigureAwait(false);
            return observer;
        }
        catch (Exception exception)
        {
            await observer.DisposeAsync().ConfigureAwait(false);

            if (exception is OperationInterruptedException or AlreadyClosedException)
            {
                throw new RabbitMqMessagingException(
                    "Could not start observing. The exchanges must exist: declare them with the same arguments " +
                    $"as the application, or start the application first. {exception.Message}",
                    exception);
            }

            throw;
        }
    }

    private async Task SubscribeAsync(CancellationToken cancellationToken)
    {
        // Server-named, exclusive and auto-deleted: it disappears with this observer.
        var queue = await _channel.QueueDeclareAsync(cancellationToken: cancellationToken).ConfigureAwait(false);

        foreach (var binding in _bindings)
        {
            await _channel
                .QueueBindAsync(queue.QueueName, binding.Exchange, binding.RoutingKey, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        _channel.ChannelShutdownAsync += (_, args) =>
        {
            _log.Complete(new IOException($"The channel closed: {args.ReplyText}"));
            return Task.CompletedTask;
        };

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += (_, delivery) =>
        {
            // The body is only valid during this handler, so the message is copied here.
            _log.Add(ToMessage(delivery));
            return Task.CompletedTask;
        };
        consumer.UnregisteredAsync += (_, _) =>
        {
            _log.Complete(new IOException("The broker cancelled the observer, for example because its queue was deleted."));
            return Task.CompletedTask;
        };

        await _channel
            .BasicConsumeAsync(queue.QueueName, autoAck: true, consumer, cancellationToken)
            .ConfigureAwait(false);
    }

    private ObservedMessage ToMessage(BasicDeliverEventArgs delivery)
    {
        var body = delivery.Body.ToArray();
        var properties = delivery.BasicProperties;
        var headers = (properties.Headers ?? new Dictionary<string, object?>())
            .ToDictionary(header => header.Key, header => Copy(header.Value), StringComparer.Ordinal);

        var (type, problem) = ObserverBinding.ResolvePayloadType(_bindings, delivery.Exchange, delivery.RoutingKey);
        object? payload = null;
        Exception? error = problem is null ? null : new InvalidOperationException(problem);

        if (type is not null)
        {
            try
            {
                payload = JsonSerializer.Deserialize(body, type, _serializerOptions);
            }
            catch (Exception exception)
            {
                // Recorded, not thrown: one bad message must not end the observation.
                error = exception;
            }
        }

        return new ObservedMessage
        {
            Source = delivery.Exchange,
            RoutingKey = delivery.RoutingKey,
            Body = body,
            ReceivedAt = _timeProvider.GetUtcNow(),
            MessageId = properties.MessageId,
            CorrelationId = properties.CorrelationId,
            CausationId = headers.GetValueOrDefault(RabbitMqMessaging.CausationIdHeader) as string,
            Headers = headers,
            Payload = payload,
            PayloadError = error,
        };
    }

    // AMQP text arrives as bytes.
    private static object? Copy(object? value) => value is byte[] bytes ? Encoding.UTF8.GetString(bytes) : value;
}
