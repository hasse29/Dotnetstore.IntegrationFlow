using Dotnetstore.IntegrationFlow.Messaging;
using MassTransit;

namespace Dotnetstore.IntegrationFlow.MassTransit;

/// <summary>
/// The MassTransit observers behind <see cref="MassTransitObserver"/>. They run inside the
/// application's pipeline, so they must not throw.
/// </summary>
internal sealed class Recorder(MessageLog published, MessageLog consumed, MessageLog faulted)
    : IPublishObserver, IReceiveObserver
{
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
        consumed.Add(Handled(context, consumerType, failure: null));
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
