using System.Net.Mime;
using System.Text;
using Dotnetstore.IntegrationFlow.Messaging;
using Dotnetstore.IntegrationFlow.Testing;
using MassTransit;
using MassTransit.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dotnetstore.IntegrationFlow.MassTransit.Tests;

public sealed record Ping(int Id, bool Fail = false);

public sealed record Command(int Id);

public sealed class Runs
{
    private int _count;

    public int Count => _count;

    public void Add() => Interlocked.Increment(ref _count);
}

public sealed class RetriedConsumer(Runs runs) : IConsumer<Ping>
{
    public Task Consume(ConsumeContext<Ping> context)
    {
        runs.Add();
        return context.Message.Fail ? throw new InvalidOperationException("refused") : Task.CompletedTask;
    }
}

public sealed class OtherConsumer : IConsumer<Ping>, IConsumer<Command>
{
    public Task Consume(ConsumeContext<Ping> context) => Task.CompletedTask;

    public Task Consume(ConsumeContext<Command> context) => Task.CompletedTask;
}

/// <summary>Against MassTransit's in-memory transport, so these need no Docker.</summary>
public sealed class ObserverTests : IAsyncLifetime
{
    private readonly MassTransitObserver _observer = new();
    private IHost? _host;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IBus Bus => _host!.Services.GetRequiredService<IBus>();

    private Runs Runs => _host!.Services.GetRequiredService<Runs>();

    public async ValueTask InitializeAsync()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton<Runs>();
        builder.Services.AddMassTransit(bus =>
        {
            bus.AddConsumer<RetriedConsumer>(c => c.UseMessageRetry(retry => retry.Immediate(2)));
            bus.AddConsumer<OtherConsumer>();
            bus.UsingInMemory((context, memory) => memory.ConfigureEndpoints(context));
        });
        builder.Services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
        builder.Services.AddMassTransitObserver(_observer);

        _host = builder.Build();
        await _host.StartAsync(Token);
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync(CancellationToken.None);
            _host.Dispose();
        }

        _observer.Dispose();
    }

    [Fact]
    public async Task Published_messages_are_recorded_with_their_metadata()
    {
        var correlationId = Guid.NewGuid();

        await Bus.Publish(
            new Ping(1),
            context =>
            {
                context.CorrelationId = correlationId;
                context.Headers.Set("tenant", "north");
            },
            Token);

        await _observer.Published.ShouldContain<Ping>().VerifyAsync(Token);
        var message = Assert.Single(_observer.Published.Messages);
        Assert.Equal(new Ping(1), message.Payload);
        Assert.Equal(correlationId.ToString(), message.CorrelationId);
        Assert.NotNull(message.MessageId);
        Assert.Equal("north", message.Headers["tenant"]);
        Assert.EndsWith(nameof(Ping), message.Source, StringComparison.Ordinal);
        Assert.Contains("\"id\": 1", Encoding.UTF8.GetString(message.Body.Span), StringComparison.Ordinal);
        Assert.Null(message.ConsumerName);
    }

    [Fact]
    public async Task Each_consumer_that_succeeds_is_recorded()
    {
        await Bus.Publish(new Ping(2), Token);

        var consumed = await _observer.Consumed.ShouldContain<Ping>().AtLeast(2).VerifyAsync(Token);

        Assert.Equal([new Ping(2), new Ping(2)], consumed);
        Assert.Equal(
            [typeof(OtherConsumer).FullName, typeof(RetriedConsumer).FullName],
            _observer.Consumed.Messages.Select(message => message.ConsumerName).Order());
        Assert.Empty(_observer.Faulted.Messages);
    }

    [Fact]
    public async Task A_failure_is_recorded_once_after_the_retries()
    {
        await Bus.Publish(new Ping(3, Fail: true), Token);

        await _observer.Published.ShouldContain<Fault<Ping>>().VerifyAsync(Token);
        await _observer.Faulted.ShouldContain<Ping>().VerifyAsync(Token);
        await _observer.Consumed.ShouldContain<Ping>().VerifyAsync(Token);

        var failure = Assert.Single(_observer.Faulted.Messages);
        Assert.Equal(3, Runs.Count);
        Assert.Equal(typeof(RetriedConsumer).FullName, failure.ConsumerName);
        Assert.IsType<InvalidOperationException>(failure.Failure);
        Assert.DoesNotContain(
            _observer.Consumed.Messages,
            message => message.ConsumerName == typeof(RetriedConsumer).FullName);
    }

    [Fact]
    public async Task A_message_that_cannot_be_read_is_not_taken_to_be_absent()
    {
        var endpoint = await Bus.GetSendEndpoint(new Uri("queue:Other"));
        await endpoint.Send(
            new Command(6),
            context => context.Serializer = new CopyBodySerializer(
                new ContentType("application/vnd.masstransit+json"), new StringMessageBody("not json")),
            Token);
        await _observer.Faulted.ReadAllAsync(Token).FirstAsync(Token);

        var failure = Assert.Single(_observer.Faulted.Messages);
        Assert.Null(failure.Payload);
        Assert.NotNull(failure.PayloadError);
        await Assert.ThrowsAsync<EventAssertionException>(
            () => _observer.Faulted.ShouldNotContain<Command>().Within(TimeSpan.FromSeconds(1)).VerifyAsync(Token));
    }

    [Fact]
    public async Task Sent_messages_are_recorded_when_consumed_but_not_as_published()
    {
        var endpoint = await Bus.GetSendEndpoint(new Uri("queue:Other"));

        await endpoint.Send(new Command(4), Token);

        await _observer.Consumed.ShouldContain<Command>().VerifyAsync(Token);
        Assert.Equal("Other", Assert.Single(_observer.Consumed.Messages).Source);
        Assert.Empty(_observer.Published.Messages);
    }

    [Fact]
    public async Task Disposing_ends_the_logs_and_keeps_what_was_recorded()
    {
        await Bus.Publish(new Ping(5), Token);
        await _observer.Consumed.ShouldContain<Ping>().AtLeast(2).VerifyAsync(Token);

        _observer.Dispose();

        Assert.Equal(2, await _observer.Consumed.ReadAllAsync(Token).CountAsync(Token));
    }
}
