using System.Net.Http.Json;
using Dotnetstore.IntegrationFlow.RabbitMQ;
using Dotnetstore.IntegrationFlow.Testing;
using Dotnetstore.IntegrationFlow.Testing.Xunit;
using MassTransit;
using MassTransitOrders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Dotnetstore.IntegrationFlow.MassTransit.Tests;

public sealed class OrdersFixture : IntegrationEnvironmentFixture
{
    private WebApplicationFactory<Program>? _factory;

    public MassTransitObserver Bus { get; } = new();

    public HttpClient Client { get; private set; } = null!;

    protected override void Configure(IIntegrationEnvironmentBuilder builder) => builder.WithRabbitMq();

    protected override ValueTask OnStartedAsync(CancellationToken cancellationToken)
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseSetting(
                "ConnectionStrings:RabbitMq",
                Environment.GetResource<RabbitMqResource>().ConnectionString);
            web.ConfigureTestServices(services =>
            {
                services.AddMassTransitObserver(Bus);

                // Consumers must be listening before a test sends its first request.
                services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
            });
        });
        Client = _factory.CreateClient();
        return ValueTask.CompletedTask;
    }

    protected override async ValueTask OnStoppingAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        Bus.Dispose();
    }
}

[Trait("Category", "Docker")]
public sealed class MassTransitSampleTests(OrdersFixture fixture) : IClassFixture<OrdersFixture>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<Guid> SubmitAsync(int quantity)
    {
        var response = await fixture.Client.PostAsJsonAsync("/orders", new NewOrder(quantity), Token);
        response.EnsureSuccessStatusCode();
        var order = await response.Content.ReadFromJsonAsync<OrderSubmitted>(Token);
        return order!.OrderId;
    }

    [Fact]
    public async Task An_order_is_published_consumed_and_leads_to_a_reservation()
    {
        var orderId = await SubmitAsync(2);

        await fixture.Bus.Consumed.ShouldContain<OrderSubmitted>()
            .Where(order => order.OrderId == orderId)
            .VerifyAsync(Token);
        await fixture.Bus.Published.ShouldContain<StockReserved>()
            .Where(reserved => reserved.OrderId == orderId)
            .VerifyAsync(Token);
    }

    [Fact]
    public async Task An_invalid_order_faults()
    {
        var orderId = await SubmitAsync(0);

        await fixture.Bus.Faulted.ShouldContain<OrderSubmitted>()
            .WhereMessage(message => message.Failure is InvalidOperationException)
            .Where(order => order.OrderId == orderId)
            .VerifyAsync(Token);

        // The first run and the two retries of the sample.
        Assert.Equal(3, fixture.Bus.Attempts.Messages.Count(attempt =>
            attempt.Payload is OrderSubmitted order && order.OrderId == orderId));
    }
}
