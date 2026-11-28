using MassTransit;
using MassTransitOrders;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddMassTransit(bus =>
{
    bus.AddConsumer<ReserveStockConsumer>(consumer => consumer.UseMessageRetry(retry => retry.Immediate(2)));

    bus.UsingRabbitMq((context, rabbit) =>
    {
        // Read here, so that a test host can override the connection string.
        var connection = context.GetRequiredService<IConfiguration>().GetConnectionString("RabbitMq")
            ?? throw new InvalidOperationException("Connection string 'RabbitMq' is not configured.");

        rabbit.Host(new Uri(connection));
        rabbit.ConfigureEndpoints(context);
    });
});

var app = builder.Build();

app.MapPost("/orders", async (NewOrder request, IPublishEndpoint bus, CancellationToken cancellationToken) =>
{
    var order = new OrderSubmitted(Guid.NewGuid(), request.Quantity);
    await bus.Publish(order, cancellationToken);

    return Results.Accepted(value: order);
});

app.Run();
