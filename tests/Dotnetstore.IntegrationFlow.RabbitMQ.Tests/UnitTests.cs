using Dotnetstore.IntegrationFlow.Messaging;

namespace Dotnetstore.IntegrationFlow.RabbitMQ.Tests;

/// <summary>Behavior that needs no Docker.</summary>
public class ObserverBindingTests
{
    [Theory]
    [InlineData("order.created", "order.created", true)]
    [InlineData("order.created", "order.deleted", false)]
    [InlineData("order.*", "order.created", true)]
    [InlineData("order.*", "order", false)]
    [InlineData("order.*", "order.line.added", false)]
    [InlineData("order.#", "order", true)]
    [InlineData("order.#", "order.line.added", true)]
    [InlineData("#.added", "order.line.added", true)]
    [InlineData("#", "", true)]
    public void Topic_matching(string pattern, string routingKey, bool expected) =>
        Assert.Equal(expected, ObserverBinding.TopicMatches(pattern, routingKey));

    [Fact]
    public void A_single_type_on_an_exchange_ignores_the_routing_key()
    {
        // Covers fanout and headers exchanges, where the key is not what routed the message.
        var resolved = ObserverBinding.ResolvePayloadType(
            [new("events", "unrelated", typeof(int))], "events", "anything");

        Assert.Equal((typeof(int), null), resolved);
    }

    [Fact]
    public void Several_types_are_told_apart_by_routing_key()
    {
        ObserverBinding[] bindings = [new("events", "a.*", typeof(int)), new("events", "b.*", typeof(string))];

        Assert.Equal(typeof(string), ObserverBinding.ResolvePayloadType(bindings, "events", "b.1").Type);
    }

    [Fact]
    public void Overlapping_types_are_reported_as_ambiguous()
    {
        ObserverBinding[] bindings = [new("events", "#", typeof(int)), new("events", "a", typeof(string))];

        var (type, problem) = ObserverBinding.ResolvePayloadType(bindings, "events", "a");

        Assert.Null(type);
        Assert.Contains("Cannot decide", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Untyped_bindings_produce_no_type()
    {
        var resolved = ObserverBinding.ResolvePayloadType([new("events", "#", null)], "events", "a");

        Assert.Equal((null, null), resolved);
    }
}

public class MessageLogTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ObservedMessage Message(string key) =>
        new() { Source = "events", RoutingKey = key, Body = default, ReceivedAt = default };

    [Fact]
    public async Task Every_reader_sees_all_messages_from_the_start_and_follows_new_ones()
    {
        var log = new MessageLog();
        log.Add(Message("first"));
        await using var reader = log.ReadAllAsync(Token).GetAsyncEnumerator(Token);

        Assert.True(await reader.MoveNextAsync());
        var pending = reader.MoveNextAsync().AsTask();
        Assert.False(pending.IsCompleted);
        log.Add(Message("second"));

        Assert.True(await pending);
        Assert.Equal("second", reader.Current.RoutingKey);
        log.Complete();
        Assert.False(await reader.MoveNextAsync());
        Assert.Equal(["first", "second"], await log.ReadAllAsync(Token).Select(m => m.RoutingKey).ToListAsync(Token));
    }

    [Fact]
    public async Task A_failure_is_thrown_after_the_recorded_messages()
    {
        var log = new MessageLog(RabbitMqObserver.ObservationFailed);
        log.Add(Message("first"));
        log.Complete(new IOException("gone"));
        log.Complete();
        var seen = new List<string>();

        var error = await Assert.ThrowsAsync<RabbitMqMessagingException>(async () =>
        {
            await foreach (var message in log.ReadAllAsync(Token))
            {
                seen.Add(message.RoutingKey);
            }
        });

        Assert.Equal(["first"], seen);
        Assert.IsType<IOException>(error.InnerException);
    }

    [Fact]
    public async Task Waiting_can_be_cancelled()
    {
        var log = new MessageLog();
        using var cancellation = new CancellationTokenSource();

        var read = log.ReadAllAsync(cancellation.Token).ToListAsync(cancellation.Token).AsTask();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
    }
}

public class RabbitMqConfigurationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Nothing_is_usable_before_the_resource_runs()
    {
        await using var environment = await IntegrationEnvironment.CreateBuilder()
            .WithRabbitMq(options => options.Map<string>("events", "text"))
            .BuildAsync(Token);
        var rabbit = environment.GetResource<RabbitMqResource>();

        Assert.Equal("rabbitmq", rabbit.Name);
        Assert.Throws<InvalidOperationException>(() => rabbit.ConnectionString);
        await Assert.ThrowsAsync<InvalidOperationException>(() => rabbit.Messages.PublishAsync("x", Token));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => rabbit.Messages.ObserveAsync(o => o.Bind<string>(), Token));
    }

    [Fact]
    public async Task Unmapped_types_and_empty_observers_are_explained()
    {
        await using var environment = await IntegrationEnvironment.CreateBuilder().WithRabbitMq().BuildAsync(Token);
        var messages = environment.GetResource<RabbitMqResource>().Messages;

        var unmapped = await Assert.ThrowsAsync<InvalidOperationException>(() => messages.PublishAsync("x", Token));
        Assert.Contains("Map<String>", unmapped.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => messages.ObserveAsync(_ => { }, Token));
        await Assert.ThrowsAsync<ArgumentException>(
            () => messages.ObserveAsync(o => o.Bind(string.Empty, "queue"), Token));
    }

    [Fact]
    public void A_type_can_be_mapped_only_once()
    {
        var options = new RabbitMqOptions().Map<string>("events", "a");

        Assert.Throws<InvalidOperationException>(() => options.Map<string>("events", "b"));
    }

    [Fact]
    public void Blank_options_are_rejected_at_registration() =>
        Assert.Throws<ArgumentException>(
            () => IntegrationEnvironment.CreateBuilder().WithRabbitMq(options => options.Password = " "));
}
