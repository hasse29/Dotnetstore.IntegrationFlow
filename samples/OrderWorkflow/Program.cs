using Npgsql;
using OrderWorkflow;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);

// Resolved lazily, so that a test host can override the connection strings.
builder.Services.AddSingleton(services => NpgsqlDataSource.Create(
    Required(services.GetRequiredService<IConfiguration>(), "Orders")));
builder.Services.AddSingleton(services => new ConnectionFactory
{
    Uri = new Uri(Required(services.GetRequiredService<IConfiguration>(), "RabbitMq")),
});
builder.Services.AddSingleton<OrderStore>();
builder.Services.AddSingleton<OrderBroker>();

// Creates the table and the queue, then consumes. Requests are served only after it has started.
builder.Services.AddHostedService<OrderProcessor>();

var app = builder.Build();

app.MapPost("/orders", async (
    NewOrder request,
    OrderStore orders,
    OrderBroker broker,
    CancellationToken cancellationToken) =>
{
    var order = await orders.AddAsync(request, cancellationToken);

    // A real system would use an outbox, so that a saved order cannot lose its event.
    await broker.PublishAsync(new OrderCreated(order.Id), cancellationToken);

    return Results.Created($"/orders/{order.Id}", order);
});

app.MapGet("/orders/{id:guid}", async (Guid id, OrderStore orders, CancellationToken cancellationToken) =>
    await orders.FindAsync(id, cancellationToken) is { } order ? Results.Ok(order) : Results.NotFound());

app.Run();

static string Required(IConfiguration configuration, string name) =>
    configuration.GetConnectionString(name)
    ?? throw new InvalidOperationException($"Connection string '{name}' is not configured.");
