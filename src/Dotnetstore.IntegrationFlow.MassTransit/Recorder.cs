using Dotnetstore.IntegrationFlow.Messaging;
using MassTransit;
using MassTransit.Middleware;
using MassTransit.Serialization;

namespace Dotnetstore.IntegrationFlow.MassTransit;

/// <summary>
/// The MassTransit observers behind <see cref="MassTransitObserver"/>. They run inside the
/// application's pipeline, so they must not throw.
/// </summary>
internal sealed class Recorder(
    MessageLog published,
    MessageLog consumed,
    MessageLog faulted,
    MessageLog attempts,
    MessageLog outboxDelivered)
    : IPublishObserver, ISendObserver, IReceiveObserver, IConfigureReceiveEndpoint, IConsumerConfigurationObserver
{
    // Delayed and scheduled redelivery report their own filter as a consumer that succeeded, when
    // all it did was arrange another delivery of a message the consumer threw on.
    // Taken from the type, so that a rename in MassTransit breaks the build instead of going unnoticed.
    private static readonly string RedeliveryFilter =
        typeof(RedeliveryRetryFilter<,>).FullName!.Split('`')[0] + "<";

    public void Configure(string name, IReceiveEndpointConfigurator configurator) =>
        configurator.ConnectConsumerConfigurationObserver(this);

    public void ConsumerConfigured<TConsumer>(IConsumerConfigurator<TConsumer> configurator)
        where TConsumer : class
    {
    }

    // A filter added here runs inside the retry filters of the bus, the endpoint and the consumer.
    public void ConsumerMessageConfigured<TConsumer, TMessage>(
        IConsumerMessageConfigurator<TConsumer, TMessage> configurator)
        where TConsumer : class
        where TMessage : class =>
        configurator.UseFilter(new AttemptFilter<TConsumer, TMessage>(this));

    public void Attempted<T>(ConsumeContext<T> context, string consumerName, Exception? failure)
        where T : class => attempts.Add(Handled(context, consumerName, failure));

    public Task PreSend<T>(SendContext<T> context)
        where T : class => Task.CompletedTask;

    // The Entity Framework outbox delivers what it stored, so the send carries bytes and no message.
    public Task PostSend<T>(SendContext<T> context)
        where T : class
    {
        if (context is SendContext<SerializedMessageBody> stored)
        {
            var body = Body(() => stored.Serializer.GetMessageBody(stored).GetBytes());
            var (payload, error) = OutboxPayload.Read(body, stored.ContentType, stored.SupportedMessageTypes);

            outboxDelivered.Add(new ObservedMessage
            {
                Source = Name(stored.DestinationAddress),
                RoutingKey = stored.RoutingKey() ?? string.Empty,
                Body = body,
                ReceivedAt = TimeProvider.System.GetUtcNow(),
                MessageId = stored.MessageId?.ToString(),
                CorrelationId = stored.CorrelationId?.ToString(),
                Headers = Headers(stored.Headers),
                Payload = payload,
                PayloadError = error,
            });
        }

        return Task.CompletedTask;
    }

    public Task SendFault<T>(SendContext<T> context, Exception exception)
        where T : class => Task.CompletedTask;

    public Task PrePublish<T>(PublishContext<T> context)
        where T : class => Task.CompletedTask;

    public Task PostPublish<T>(PublishContext<T> context)
        where T : class
    {
        published.Add(new ObservedMessage
        {
            Source = Name(context.DestinationAddress),
            RoutingKey = context.RoutingKey() ?? string.Empty,
            Body = Body(() => context.Serializer.GetMessageBody(context).GetBytes()),
            ReceivedAt = TimeProvider.System.GetUtcNow(),
            MessageId = context.MessageId?.ToString(),
            CorrelationId = context.CorrelationId?.ToString(),
            Headers = Headers(context.Headers),
            Payload = context.Message,
        });

        return Task.CompletedTask;
    }

    // The failure reaches the code that published.
    public Task PublishFault<T>(PublishContext<T> context, Exception exception)
        where T : class => Task.CompletedTask;

    public Task PreReceive(ReceiveContext context) => Task.CompletedTask;

    public Task PostReceive(ReceiveContext context) => Task.CompletedTask;

    public Task PostConsume<T>(ConsumeContext<T> context, TimeSpan duration, string consumerType)
        where T : class
    {
        if (!consumerType.StartsWith(RedeliveryFilter, StringComparison.Ordinal))
        {
            consumed.Add(Handled(context, consumerType, failure: null));
        }

        return Task.CompletedTask;
    }

    public Task ConsumeFault<T>(
        ConsumeContext<T> context,
        TimeSpan duration,
        string consumerType,
        Exception exception)
        where T : class
    {
        faulted.Add(Handled(context, consumerType, exception));
        return Task.CompletedTask;
    }

    // A failure before any consumer was reached, such as an unreadable message.
    public Task ReceiveFault(ReceiveContext context, Exception exception)
    {
        faulted.Add(new ObservedMessage
        {
            Source = Name(context.InputAddress),
            RoutingKey = string.Empty,
            Body = Body(context.GetBody),
            ReceivedAt = TimeProvider.System.GetUtcNow(),
            Failure = exception,

            // Its type is unknown, so no assertion may take it to be absent.
            PayloadError = new IntegrationFlowException("It failed before reaching a consumer, so it was not read."),
        });

        return Task.CompletedTask;
    }

    private static ObservedMessage Handled<T>(ConsumeContext<T> context, string consumerName, Exception? failure)
        where T : class => new()
        {
            Source = Name(context.ReceiveContext.InputAddress),
            RoutingKey = context.RoutingKey() ?? string.Empty,
            Body = Body(context.ReceiveContext.GetBody),
            ReceivedAt = TimeProvider.System.GetUtcNow(),
            MessageId = context.MessageId?.ToString(),
            CorrelationId = context.CorrelationId?.ToString(),
            Headers = Headers(context.Headers),
            Payload = context.Message,
            ConsumerName = consumerName,
            Failure = failure,
        };

    // The last segment: the exchange or queue, without the host and virtual host.
    private static string Name(Uri? address) =>
        address is null ? string.Empty : Uri.UnescapeDataString(address.Segments[^1]);

    private static ReadOnlyMemory<byte> Body(Func<byte[]> read)
    {
        try
        {
            return read();
        }
#pragma warning disable CA1031 // The body is extra information; failing to read it must not fail the application.
        catch (Exception)
#pragma warning restore CA1031
        {
            return default;
        }
    }

    private static Dictionary<string, object?> Headers(global::MassTransit.Headers headers) =>
        headers.GetAll().ToDictionary(header => header.Key, object? (header) => header.Value, StringComparer.Ordinal);
}
