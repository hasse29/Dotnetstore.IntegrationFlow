using Dotnetstore.IntegrationFlow.PostgreSql;
using Dotnetstore.IntegrationFlow.RabbitMQ;
using Dotnetstore.IntegrationFlow.Testing;
using Dotnetstore.IntegrationFlow.Testing.Xunit;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dotnetstore.IntegrationFlow.MassTransit.Tests;

public sealed record Invoiced(Guid Id, string Customer);

public sealed record Bill(Guid Id, bool Fail);

public sealed class BillingContext(DbContextOptions<BillingContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }
}

public sealed class BillConsumer : IConsumer<Bill>
{
    public async Task Consume(ConsumeContext<Bill> context)
    {
        await context.Publish(new Invoiced(context.Message.Id, "consumer"), context.CancellationToken);

        if (context.Message.Fail)
        {
            throw new InvalidOperationException("failed after publishing");
        }
    }
}

/// <summary>An application using MassTransit's Entity Framework outbox, for publishers and a consumer.</summary>
public sealed class OutboxFixture : IntegrationEnvironmentFixture
{
    private IHost? _host;

    public MassTransitObserver Bus { get; } = new();

    public IServiceProvider Services => _host!.Services;

    protected override void Configure(IIntegrationEnvironmentBuilder builder) =>
        builder.WithPostgreSql().WithRabbitMq();

    protected override async ValueTask OnStartedAsync(CancellationToken cancellationToken)
    {
        var database = Environment.GetResource<PostgreSqlResource>().ConnectionString;
        var broker = Environment.GetResource<RabbitMqResource>().ConnectionString;
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddDbContext<BillingContext>(options => options.UseNpgsql(database));
        builder.Services.AddMassTransit(bus =>
        {
            bus.AddConsumer<BillConsumer>();
            bus.AddEntityFrameworkOutbox<BillingContext>(outbox =>
            {
                outbox.UsePostgres();
                outbox.UseBusOutbox();
                outbox.QueryDelay = TimeSpan.FromMilliseconds(200);
            });
            bus.AddConfigureEndpointsCallback(
                (context, _, endpoint) => endpoint.UseEntityFrameworkOutbox<BillingContext>(context));
            bus.UsingRabbitMq((context, rabbit) =>
            {
                rabbit.Host(new Uri(broker));
                rabbit.ConfigureEndpoints(context);
            });
        });
        builder.Services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
        builder.Services.AddMassTransitObserver(Bus);
        _host = builder.Build();

        // Before the host starts: the delivery service reads these tables.
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<BillingContext>().Database
                .EnsureCreatedAsync(cancellationToken);
        }

        await _host.StartAsync(cancellationToken);
    }

    protected override async ValueTask OnStoppingAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }

        Bus.Dispose();
    }
}

[Trait("Category", "Docker")]
public sealed class OutboxTests(OutboxFixture fixture) : IClassFixture<OutboxFixture>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_message_is_delivered_only_after_the_changes_are_saved()
    {
        var id = Guid.NewGuid();
        var correlationId = Guid.NewGuid();
        await using var scope = fixture.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BillingContext>();

        await scope.ServiceProvider.GetRequiredService<IPublishEndpoint>().Publish(
            new Invoiced(id, "north"),
            context =>
            {
                context.CorrelationId = correlationId;
                context.Headers.Set("tenant", "north");
            },
            Token);

        await fixture.Bus.OutboxDelivered.ShouldNotContain<Invoiced>()
            .Where(invoice => invoice.Id == id)
            .Within(TimeSpan.FromSeconds(1))
            .VerifyAsync(Token);

        await database.SaveChangesAsync(Token);

        await fixture.Bus.OutboxDelivered.ShouldContain<Invoiced>()
            .Where(invoice => invoice == new Invoiced(id, "north"))
            .VerifyAsync(Token);
        var delivered = Assert.Single(
            fixture.Bus.OutboxDelivered.Messages,
            message => message.CorrelationId == correlationId.ToString());
        Assert.Equal("north", delivered.Headers["tenant"]);
        Assert.NotNull(delivered.MessageId);
        Assert.Null(delivered.PayloadError);
        Assert.EndsWith(nameof(Invoiced), delivered.Source, StringComparison.Ordinal);
        Assert.DoesNotContain(
            fixture.Bus.Published.Messages,
            message => message.Payload is Invoiced invoice && invoice.Id == id);
    }

    [Fact]
    public async Task A_failing_consumer_delivers_nothing_and_a_successful_one_does()
    {
        var failed = Guid.NewGuid();
        var succeeded = Guid.NewGuid();
        var bus = fixture.Services.GetRequiredService<IBus>();

        await bus.Publish(new Bill(failed, Fail: true), Token);
        await fixture.Bus.Faulted.ShouldContain<Bill>().Where(bill => bill.Id == failed).VerifyAsync(Token);
        await bus.Publish(new Bill(succeeded, Fail: false), Token);

        await fixture.Bus.OutboxDelivered.ShouldContain<Invoiced>()
            .Where(invoice => invoice.Id == succeeded)
            .VerifyAsync(Token);
        await fixture.Bus.OutboxDelivered.ShouldNotContain<Invoiced>()
            .Where(invoice => invoice.Id == failed)
            .Within(TimeSpan.FromSeconds(1))
            .VerifyAsync(Token);
    }
}

public sealed class OutboxPayloadTests
{
    public sealed record Nested(int Id);

    private static (object? Payload, Exception? Error) Read(string urn, string contentType = "application/vnd.masstransit+json") =>
        OutboxPayload.Read("""{"message":{"id":5}}"""u8.ToArray(), new(contentType), [urn]);

    [Fact]
    public void Nested_types_are_found() =>
        Assert.Equal(new Nested(5), Read(MessageUrn.ForTypeString<Nested>()).Payload);

    [Theory]
    [InlineData("urn:message:Nowhere:Unknown", "application/vnd.masstransit+json", "No loaded type")]
    [InlineData("urn:message:Nowhere:Unknown", "application/json", "Only the default JSON envelope")]
    public void What_cannot_be_read_is_explained(string urn, string contentType, string reason)
    {
        var (payload, error) = Read(urn, contentType);

        Assert.Null(payload);
        Assert.Contains(reason, error!.Message, StringComparison.Ordinal);
    }
}
