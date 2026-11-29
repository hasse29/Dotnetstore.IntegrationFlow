using System.Text;
using Dotnetstore.IntegrationFlow.Messaging;
using RabbitMQ.Client;

namespace Dotnetstore.IntegrationFlow.RabbitMQ.Tests;

public sealed record OrderCreated(int OrderId);

public sealed record OrderCancelled(int OrderId, string Reason);

internal static class Observed
{
    /// <summary>Reads the first <paramref name="count"/> messages, failing instead of hanging.</summary>
    public static async Task<List<ObservedMessage>> TakeAsync(IMessageLog log, int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        return await log.ReadAllAsync(timeout.Token).Take(count).ToListAsync(timeout.Token);
    }
}

/// <summary>One broker shared by the tests. Each test uses its own exchange.</summary>
public sealed class RabbitMqFixture : IAsyncLifetime
{
    private IIntegrationEnvironment? _environment;

    public RabbitMqResource Rabbit => _environment!.GetResource<RabbitMqResource>();

    public async ValueTask InitializeAsync() =>
        _environment = await IntegrationEnvironment.CreateBuilder()
            .WithRabbitMq(options =>
            {
                options.Username = "tester";
                options.Password = "p@ss:word/with #chars";
                options.VirtualHost = "integration tests";
            })
            .BuildAndStartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (_environment is not null)
        {
            await _environment.DisposeAsync();
        }
    }
}

[Trait("Category", "Docker")]
public sealed class RabbitMqMessagingTests(RabbitMqFixture fixture) : IClassFixture<RabbitMqFixture>, IAsyncLifetime
{
    private readonly string _exchange = $"orders-{Guid.NewGuid():N}";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private RabbitMqMessaging Messages => fixture.Rabbit.Messages;

    public async ValueTask InitializeAsync() =>
        await Messages.DeclareExchangeAsync(_exchange, cancellationToken: Token);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task PublishAsync<T>(T message, string routingKey, Action<RabbitMqPublishOptions>? configure = null)
        where T : notnull =>
        Messages.PublishAsync(
            message,
            options =>
            {
                options.Exchange = _exchange;
                options.RoutingKey = routingKey;
                configure?.Invoke(options);
            },
            Token);

    private Task<RabbitMqObserver> ObserveOrdersAsync() =>
        Messages.ObserveAsync(o => o.Bind<OrderCreated>(_exchange, "order.created"), Token);

    [Fact]
    public async Task A_message_through_an_exchange_to_exchange_binding_is_deserialized()
    {
        var upstream = $"upstream-{Guid.NewGuid():N}";
        await Messages.DeclareExchangeAsync(upstream, cancellationToken: Token);
        var factory = new ConnectionFactory { Uri = new Uri(fixture.Rabbit.ConnectionString) };
        await using var connection = await factory.CreateConnectionAsync(Token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Token);
        await channel.ExchangeBindAsync(_exchange, upstream, "#", cancellationToken: Token);
        await using var observer = await ObserveOrdersAsync();

        await Messages.PublishAsync(
            new OrderCreated(5),
            options =>
            {
                options.Exchange = upstream;
                options.RoutingKey = "order.created";
            },
            Token);

        var message = Assert.Single(await Observed.TakeAsync(observer, 1));
        Assert.Equal(new OrderCreated(5), message.Payload);
        Assert.Equal(upstream, message.Source);
    }

    [Fact]
    public async Task Observes_a_published_message_with_its_metadata()
    {
        await using var observer = await ObserveOrdersAsync();

        await PublishAsync(new OrderCreated(42), "order.created", options =>
        {
            options.MessageId = "message-1";
            options.CorrelationId = "correlation-1";
            options.CausationId = "causation-1";
            options.Headers["tenant"] = "north";
            options.Headers["attempt"] = 2;
        });

        var message = Assert.Single(await Observed.TakeAsync(observer, 1));
        Assert.Equal(new OrderCreated(42), message.Payload);
        Assert.Null(message.PayloadError);
        Assert.Equal((_exchange, "order.created"), (message.Source, message.RoutingKey));
        Assert.Equal("message-1", message.MessageId);
        Assert.Equal("correlation-1", message.CorrelationId);
        Assert.Equal("causation-1", message.CausationId);
        Assert.Equal("north", message.Headers["tenant"]);
        Assert.Equal(2, message.Headers["attempt"]);
        Assert.Equal("""{"orderId":42}""", Encoding.UTF8.GetString(message.Body.Span));
    }

    [Fact]
    public async Task Messages_published_before_observing_are_not_seen()
    {
        await Messages.PublishAsync(new OrderCreated(1), options =>
        {
            options.Exchange = _exchange;
            options.RoutingKey = "order.created";
            options.RequireRouting = false;
        }, Token);
        await using var observer = await ObserveOrdersAsync();

        await PublishAsync(new OrderCreated(2), "order.created");

        var message = Assert.Single(await Observed.TakeAsync(observer, 1));
        Assert.Equal(new OrderCreated(2), message.Payload);
    }

    [Fact]
    public async Task Observing_takes_nothing_from_application_queues()
    {
        var queue = $"billing-{Guid.NewGuid():N}";
        await Messages.DeclareQueueAsync(queue, cancellationToken: Token);
        await Messages.BindQueueAsync(queue, _exchange, "order.*", Token);
        await using var first = await ObserveOrdersAsync();
        await using var second = await ObserveOrdersAsync();

        await PublishAsync(new OrderCreated(7), "order.created");

        Assert.Single(await Observed.TakeAsync(first, 1));
        Assert.Single(await Observed.TakeAsync(second, 1));

        // The application's own client, using the connection string, still finds the message.
        var factory = new ConnectionFactory { Uri = new Uri(fixture.Rabbit.ConnectionString) };
        await using var connection = await factory.CreateConnectionAsync(Token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Token);
        var delivered = await channel.BasicGetAsync(queue, autoAck: true, Token);
        Assert.NotNull(delivered);
    }

    [Fact]
    public async Task Keeps_publish_order_across_types_and_wildcards()
    {
        await using var observer = await Messages.ObserveAsync(
            o => o
                .Bind<OrderCreated>(_exchange, "*.created")
                .Bind<OrderCancelled>(_exchange, "order.cancelled"),
            Token);

        for (var id = 1; id <= 20; id++)
        {
            await PublishAsync(new OrderCreated(id), "order.created");
            await PublishAsync(new OrderCancelled(id, "test"), "order.cancelled");
        }

        var messages = await Observed.TakeAsync(observer, 40);
        var expected = Enumerable.Range(1, 20)
            .SelectMany(id => new object[] { new OrderCreated(id), new OrderCancelled(id, "test") });
        Assert.Equal(expected, messages.Select(message => message.Payload!));
    }

    [Fact]
    public async Task An_unreadable_body_is_recorded_and_observation_continues()
    {
        await using var observer = await ObserveOrdersAsync();

        await PublishAsync("not an order", "order.created");
        await PublishAsync(new OrderCreated(3), "order.created");

        var messages = await Observed.TakeAsync(observer, 2);
        Assert.Null(messages[0].Payload);
        Assert.NotNull(messages[0].PayloadError);
        Assert.Equal(new OrderCreated(3), messages[1].Payload);
    }

    [Fact]
    public async Task A_MassTransit_envelope_is_not_read_as_the_message()
    {
        await using var observer = await ObserveOrdersAsync();

        // As MassTransit labels it on the wire.
        var factory = new ConnectionFactory { Uri = new Uri(fixture.Rabbit.ConnectionString) };
        await using var connection = await factory.CreateConnectionAsync(Token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Token);
        await channel.BasicPublishAsync(
            _exchange,
            "order.created",
            mandatory: true,
            new BasicProperties { ContentType = "application/vnd.masstransit+json" },
            """{"messageId":"1","message":{"orderId":42}}"""u8.ToArray(),
            Token);

        var message = Assert.Single(await Observed.TakeAsync(observer, 1));
        Assert.Null(message.Payload);
        Assert.IsType<RabbitMqMessagingException>(message.PayloadError);
    }

    [Fact]
    public async Task Publishing_with_no_queue_fails_unless_routing_is_not_required()
    {
        var error = await Assert.ThrowsAsync<RabbitMqMessagingException>(
            () => PublishAsync(new OrderCreated(1), "order.created"));

        Assert.Contains("No queue received", error.Message, StringComparison.Ordinal);
        await PublishAsync(new OrderCreated(1), "order.created", options => options.RequireRouting = false);
    }

    [Fact]
    public async Task Missing_exchanges_are_reported_and_do_not_break_later_operations()
    {
        await Assert.ThrowsAsync<RabbitMqMessagingException>(() => Messages.PublishAsync(
            new OrderCreated(1),
            options => (options.Exchange, options.RoutingKey) = ("missing", "x"),
            Token));
        var error = await Assert.ThrowsAsync<RabbitMqMessagingException>(
            () => Messages.ObserveAsync(o => o.Bind("missing", "#"), Token));
        Assert.Contains("must exist", error.Message, StringComparison.Ordinal);

        await using var observer = await ObserveOrdersAsync();
        await PublishAsync(new OrderCreated(5), "order.created");
        Assert.Single(await Observed.TakeAsync(observer, 1));
    }

    [Fact]
    public async Task Disposing_an_observer_ends_its_log_and_keeps_the_messages()
    {
        var observer = await ObserveOrdersAsync();
        await PublishAsync(new OrderCreated(9), "order.created");
        await Observed.TakeAsync(observer, 1);

        await observer.DisposeAsync();
        await observer.DisposeAsync();

        Assert.Single(await observer.ReadAllAsync(Token).ToListAsync(Token));
        Assert.Single(observer.Messages);
    }
}

[Trait("Category", "Docker")]
public class RabbitMqLifecycleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Mapped_types_need_no_route_and_stopping_fails_open_observers()
    {
        await using var environment = await IntegrationEnvironment.CreateBuilder()
            .WithRabbitMq(options =>
            {
                options.EnableManagementPlugin = true;
                options.Map<OrderCreated>("orders", "order.created");
            })
            .BuildAndStartAsync(Token);
        var rabbit = environment.GetResource<RabbitMqResource>();
        await rabbit.Messages.DeclareExchangeAsync("orders", cancellationToken: Token);
        var observer = await rabbit.Messages.ObserveAsync(o => o.Bind<OrderCreated>(), Token);
        await rabbit.Messages.PublishAsync(new OrderCreated(1), Token);
        Assert.Equal(new OrderCreated(1), Assert.Single(await Observed.TakeAsync(observer, 1)).Payload);

        using (var http = new HttpClient())
        {
            var response = await http.GetAsync(rabbit.ManagementUri, Token);
            Assert.True(response.IsSuccessStatusCode);
        }

        await environment.StopAsync(Token);

        // A reader must not mistake a dead observer for "no more messages".
        await Assert.ThrowsAsync<RabbitMqMessagingException>(() => Observed.TakeAsync(observer, 2));
        await observer.DisposeAsync();
        Assert.Throws<InvalidOperationException>(() => rabbit.ConnectionString);
    }
}
