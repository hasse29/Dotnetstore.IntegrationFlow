using Dotnetstore.IntegrationFlow.Messaging;
using Dotnetstore.IntegrationFlow.Testing;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dotnetstore.IntegrationFlow.MassTransit.Tests;

public sealed record Job(int FailingRuns);

public sealed class JobRuns
{
    private int _count;

    public int Next() => Interlocked.Increment(ref _count);
}

public sealed class JobConsumer(JobRuns runs) : IConsumer<Job>
{
    public Task Consume(ConsumeContext<Job> context) =>
        runs.Next() <= context.Message.FailingRuns
            ? throw new InvalidOperationException("not yet")
            : Task.CompletedTask;
}

public sealed class JobConsumerDefinition : ConsumerDefinition<JobConsumer>
{
    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<JobConsumer> consumerConfigurator,
        IRegistrationContext context) => consumerConfigurator.UseMessageRetry(retry => retry.Immediate(3));
}

// Nested, so that the two logs are shown to name such a consumer alike.
public static class Nesting
{
    public sealed class RefusingConsumer : IConsumer<Job>
    {
        public Task Consume(ConsumeContext<Job> context) => throw new InvalidOperationException("never");
    }
}

public sealed class NestedConsumerTests
{
    [Fact]
    public async Task A_nested_consumer_that_is_redelivered_is_not_recorded_as_consumed()
    {
        var token = TestContext.Current.CancellationToken;
        using var observer = new MassTransitObserver();
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddMassTransit(bus =>
        {
            bus.AddConsumer<Nesting.RefusingConsumer>(c => c.UseDelayedRedelivery(r => r.Immediate(1)));
            bus.UsingInMemory((context, memory) =>
            {
                memory.UseDelayedMessageScheduler();
                memory.ConfigureEndpoints(context);
            });
        });
        builder.Services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
        builder.Services.AddMassTransitObserver(observer);
        using var host = builder.Build();
        await host.StartAsync(token);

        await host.Services.GetRequiredService<IBus>().Publish(new Job(0), token);
        await observer.Faulted.ShouldContain<Job>().VerifyAsync(token);

        Assert.Empty(observer.Consumed.Messages);
        Assert.Equal(
            observer.Faulted.Messages[0].ConsumerName,
            Assert.Single(observer.Attempts.Messages.Select(attempt => attempt.ConsumerName).Distinct()));
        await host.StopAsync(token);
    }
}

public sealed class RedeliveryReportTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task The_redelivery_filter_is_not_recorded_as_a_consumer(bool manualEndpoint, bool scheduled)
    {
        var token = TestContext.Current.CancellationToken;
        using var observer = new MassTransitObserver();
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton<JobRuns>();
        builder.Services.AddMassTransit(bus =>
        {
            var consumer = bus.AddConsumer<JobConsumer>(c =>
            {
                if (scheduled)
                {
                    c.UseScheduledRedelivery(r => r.Immediate(1));
                }
                else
                {
                    c.UseDelayedRedelivery(r => r.Immediate(1));
                }
            });

            if (manualEndpoint)
            {
                consumer.ExcludeFromConfigureEndpoints();
            }

            bus.UsingInMemory((context, memory) =>
            {
                memory.UseDelayedMessageScheduler();

                if (manualEndpoint)
                {
                    memory.ReceiveEndpoint("manual", endpoint => endpoint.ConfigureConsumer<JobConsumer>(context));
                }

                memory.ConfigureEndpoints(context);
            });
        });
        builder.Services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
        builder.Services.AddMassTransitObserver(observer);
        using var host = builder.Build();
        await host.StartAsync(token);

        await host.Services.GetRequiredService<IBus>().Publish(new Job(int.MaxValue), token);
        await observer.Faulted.ShouldContain<Job>().VerifyAsync(token);

        Assert.Empty(observer.Consumed.Messages);
        Assert.Equal(manualEndpoint ? 0 : 2, observer.Attempts.Messages.Count);
        await host.StopAsync(token);
    }
}

public enum RetryOn
{
    Bus,
    Consumer,
    ConsumerDefinition,
    ConsumerMessage,
    EndpointCallback,
    Redelivery,
}

public sealed class AttemptTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(RetryOn.Bus)]
    [InlineData(RetryOn.Consumer)]
    [InlineData(RetryOn.ConsumerDefinition)]
    [InlineData(RetryOn.ConsumerMessage)]
    [InlineData(RetryOn.EndpointCallback)]
    [InlineData(RetryOn.Redelivery)]
    public async Task Every_attempt_is_recorded_wherever_retry_is_configured(RetryOn retryOn)
    {
        using var observer = new MassTransitObserver();
        using var host = await StartAsync(observer, retryOn);

        await host.Services.GetRequiredService<IBus>().Publish(new Job(FailingRuns: 2), Token);
        await observer.Consumed.ShouldContain<Job>().VerifyAsync(Token);

        // The third attempt succeeded, so there will be no more.
        var attempts = observer.Attempts.Messages;
        Assert.Equal(3, attempts.Count);
        Assert.Single(observer.Consumed.Messages);
        Assert.Empty(observer.Faulted.Messages);
        Assert.Equal([true, true, false], attempts.Select(attempt => attempt.Failure is InvalidOperationException));
        Assert.All(attempts, attempt => Assert.Equal(typeof(JobConsumer).FullName, attempt.ConsumerName));
        Assert.All(attempts, attempt => Assert.Equal(new Job(2), attempt.Payload));
        await host.StopAsync(Token);
    }

    [Theory]
    [InlineData(RetryOn.Consumer)]
    [InlineData(RetryOn.Redelivery)]
    public async Task A_consumer_that_always_throws_is_never_recorded_as_consumed(RetryOn retryOn)
    {
        using var observer = new MassTransitObserver();
        using var host = await StartAsync(observer, retryOn);

        await host.Services.GetRequiredService<IBus>().Publish(new Job(FailingRuns: int.MaxValue), Token);
        await observer.Faulted.ShouldContain<Job>().VerifyAsync(Token);

        Assert.Equal(4, observer.Attempts.Messages.Count);
        Assert.Single(observer.Faulted.Messages);
        Assert.Empty(observer.Consumed.Messages);
        await host.StopAsync(Token);
    }

    private static async Task<IHost> StartAsync(MassTransitObserver observer, RetryOn retryOn)
    {
        static void Retry(IRetryConfigurator retry) => retry.Immediate(3);

        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton<JobRuns>();
        builder.Services.AddMassTransit(bus =>
        {
            switch (retryOn)
            {
                case RetryOn.Consumer:
                    bus.AddConsumer<JobConsumer>(c => c.UseMessageRetry(Retry));
                    break;
                case RetryOn.ConsumerDefinition:
                    bus.AddConsumer<JobConsumer, JobConsumerDefinition>();
                    break;
                case RetryOn.ConsumerMessage:
                    bus.AddConsumer<JobConsumer>(c => c.Message<Job>(m => m.UseMessageRetry(Retry)));
                    break;
                case RetryOn.Redelivery:
                    bus.AddConsumer<JobConsumer>(c => c.UseDelayedRedelivery(r => r.Immediate(3)));
                    break;
                default:
                    bus.AddConsumer<JobConsumer>();
                    break;
            }

            if (retryOn == RetryOn.EndpointCallback)
            {
                bus.AddConfigureEndpointsCallback((_, endpoint) => endpoint.UseMessageRetry(Retry));
            }

            bus.UsingInMemory((context, memory) =>
            {
                memory.UseDelayedMessageScheduler();

                if (retryOn == RetryOn.Bus)
                {
                    memory.UseMessageRetry(Retry);
                }

                memory.ConfigureEndpoints(context);
            });
        });
        builder.Services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
        builder.Services.AddMassTransitObserver(observer);

        var host = builder.Build();
        await host.StartAsync(Token);
        return host;
    }
}
