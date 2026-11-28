using System.Net;
using System.Net.Http.Json;
using Dotnetstore.IntegrationFlow.PostgreSql;
using Dotnetstore.IntegrationFlow.RabbitMQ;
using Dotnetstore.IntegrationFlow.Testing;
using Dotnetstore.IntegrationFlow.Testing.Xunit;
using Microsoft.AspNetCore.Mvc.Testing;
using OrderWorkflow;

namespace Dotnetstore.IntegrationFlow.EndToEnd.Tests;

/// <summary>PostgreSQL, RabbitMQ and the application under test.</summary>
public sealed class OrderWorkflowFixture : IntegrationEnvironmentFixture
{
    private WebApplicationFactory<Program>? _application;
    private HttpClient? _client;

    public HttpClient Client => _client!;

    public PostgreSqlResource Postgres => Environment.GetResource<PostgreSqlResource>();

    public RabbitMqResource Rabbit => Environment.GetResource<RabbitMqResource>();

    protected override void Configure(IIntegrationEnvironmentBuilder builder) => builder
        .WithPostgreSql()
        .WithRabbitMq(options => options.Map<OrderCreated>(OrderBroker.Exchange, OrderBroker.RoutingKey));

    protected override ValueTask OnStartedAsync(CancellationToken cancellationToken)
    {
        var postgres = Postgres.ConnectionString;
        var rabbit = Rabbit.ConnectionString;

        _application = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("ConnectionStrings:Orders", postgres);
            host.UseSetting("ConnectionStrings:RabbitMq", rabbit);
        });

        // Starts the application, which creates its table and queue.
        _client = _application.CreateClient();
        return ValueTask.CompletedTask;
    }

    protected override async ValueTask OnStoppingAsync()
    {
        _client?.Dispose();

        if (_application is not null)
        {
            await _application.DisposeAsync();
        }
    }
}

[Trait("Category", "Docker")]
public sealed class OrderWorkflowTests(OrderWorkflowFixture fixture) : IClassFixture<OrderWorkflowFixture>, IAsyncLifetime
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await fixture.Postgres.ResetAsync(Token).ConfigureAwait(false);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("keyboard", 1)]
    [InlineData("monitor", 2)]
    public async Task Creating_an_order_publishes_an_event_that_gets_processed(string product, int quantity)
    {
        // Bound before the request, so the event cannot be missed.
        await using var observer = await fixture.Rabbit.Messages.ObserveAsync(o => o.Bind<OrderCreated>(), Token);

        var response = await fixture.Client.PostAsJsonAsync("/orders", new NewOrder(product, quantity), Token);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<Order>(Token))!;

        await observer.ShouldContain<OrderCreated>()
            .Where(message => message.OrderId == created.Id)
            .WithCorrelationId(created.Id.ToString())
            .Within(TimeSpan.FromSeconds(10))
            .VerifyAsync(Token);

        Order? stored = null;
        await Eventually
            .That(async cancellationToken =>
            {
                stored = await fixture.Client.GetFromJsonAsync<Order>($"/orders/{created.Id}", cancellationToken);
                return stored?.Status == "Processed";
            })
            .DescribedAs("the consumer to process the order")
            .VerifyAsync(Token);

        Assert.Equal((product, quantity), (stored!.Product, stored.Quantity));
    }
}
