using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace OrderWorkflow;

/// <summary>Consumes OrderCreated and marks the order as processed.</summary>
public sealed partial class OrderProcessor(OrderBroker broker, OrderStore orders, ILogger<OrderProcessor> logger)
    : IHostedService, IAsyncDisposable
{
    private const string Queue = "orders.processing";

    private IChannel? _channel;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await orders.CreateSchemaAsync(cancellationToken);

        var connection = await broker.ConnectAsync(cancellationToken);
        var channel = _channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            OrderBroker.Exchange, ExchangeType.Topic, durable: true, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            Queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            Queue, OrderBroker.Exchange, OrderBroker.RoutingKey, cancellationToken: cancellationToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var message = JsonSerializer.Deserialize<OrderCreated>(delivery.Body.Span, JsonSerializerOptions.Web)!;
                await orders.MarkProcessedAsync(message.OrderId, delivery.CancellationToken);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: delivery.CancellationToken);
            }
            catch (Exception exception)
            {
                LogProcessingFailed(logger, exception);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, cancellationToken: delivery.CancellationToken);
            }
        };

        await channel.BasicConsumeAsync(Queue, autoAck: false, consumer, cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_channel is not null)
        {
            await _channel.CloseAsync(cancellationToken);
        }
    }

    [LoggerMessage(1, LogLevel.Error, "Could not process a message")]
    private static partial void LogProcessingFailed(ILogger logger, Exception exception);

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }
    }
}
