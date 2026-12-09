# Your first integration test

This tests the [order workflow sample](../../samples/OrderWorkflow): an HTTP request saves an order in PostgreSQL and publishes `OrderCreated`; a consumer then marks the order as processed.

You need .NET 10 or .NET 11, Docker with Linux containers, and xUnit v3. The packages are not on NuGet yet, so reference the projects under `src/`: `Testing.Xunit`, `PostgreSql` and `RabbitMQ`. Add `Microsoft.AspNetCore.Mvc.Testing` to host the application.

## 1. Describe the environment

```csharp
using System.Net.Http.Json;
using Dotnetstore.IntegrationFlow;
using Dotnetstore.IntegrationFlow.PostgreSql;
using Dotnetstore.IntegrationFlow.RabbitMQ;
using Dotnetstore.IntegrationFlow.Testing;
using Dotnetstore.IntegrationFlow.Testing.Xunit;
using Microsoft.AspNetCore.Mvc.Testing;
using OrderWorkflow;
using Xunit;

public sealed class OrderFixture : IntegrationEnvironmentFixture
{
    private WebApplicationFactory<Program>? _application;

    public HttpClient Client { get; private set; } = null!;

    protected override void Configure(IIntegrationEnvironmentBuilder builder) => builder
        .WithPostgreSql()
        .WithRabbitMq(options => options.Map<OrderCreated>("orders", "order.created"));

    protected override ValueTask OnStartedAsync(CancellationToken cancellationToken)
    {
        var postgres = Environment.GetResource<PostgreSqlResource>().ConnectionString;
        var rabbit = Environment.GetResource<RabbitMqResource>().ConnectionString;

        _application = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("ConnectionStrings:Orders", postgres);
            host.UseSetting("ConnectionStrings:RabbitMq", rabbit);
        });
        Client = _application.CreateClient();

        return ValueTask.CompletedTask;
    }

    protected override async ValueTask OnStoppingAsync()
    {
        if (_application is not null)
        {
            await _application.DisposeAsync();
        }
    }
}
```

## 2. Test the whole flow

```csharp
public sealed class OrderTests(OrderFixture fixture) : IClassFixture<OrderFixture>
{
    [Fact]
    public async Task A_new_order_is_processed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var rabbit = fixture.Environment.GetResource<RabbitMqResource>();

        // Open the observer before the action, so the event cannot be missed.
        await using var observer = await rabbit.Messages.ObserveAsync(
            o => o.Bind<OrderCreated>(), cancellationToken);

        var response = await fixture.Client.PostAsJsonAsync(
            "/orders", new NewOrder("keyboard", 1), cancellationToken);
        var order = (await response.Content.ReadFromJsonAsync<Order>(cancellationToken))!;

        await observer.ShouldContain<OrderCreated>()
            .Where(message => message.OrderId == order.Id)
            .Within(TimeSpan.FromSeconds(10))
            .VerifyAsync(cancellationToken);

        // Seeing the event does not mean it was consumed. Check the effect.
        await Eventually
            .That(async token =>
                (await fixture.Client.GetFromJsonAsync<Order>($"/orders/{order.Id}", token))!.Status == "Processed")
            .DescribedAs("the order to be processed")
            .Within(TimeSpan.FromSeconds(10))
            .VerifyAsync(cancellationToken);
    }
}
```

Run it with `dotnet test`. The containers are started once for the class and removed afterwards.

## Event assertions

Assertions run against anything an observer records.

| Call | Meaning |
|---|---|
| `ShouldContain<T>()` | One match or more; returns as soon as there is one |
| `.AtLeast(n)` | `n` matches or more |
| `.Exactly(n)` | Exactly `n` during the whole window, for example to detect duplicates |
| `ShouldNotContain<T>()` | No match during the window, and no message that could not be read |
| `.Where(...)` | Filter on the payload |
| `.WhereMessage(...)` | Filter on metadata, such as headers |
| `.WithCorrelationId(id)` | Filter on correlation ID |
| `.Within(time)` | The window; 10 s by default |
| `ShouldContainInOrder().Then<A>().Then<B>()` | Order within one observer; other messages may come between |
| `WaitForAsync<T>()` | Returns the first match |

- `Exactly` and `ShouldNotContain` require `Within`, and always take that long. They say nothing about what happens afterwards.
- A message that could not be read has a `PayloadError`, and could be anything. So `Exactly` and `ShouldNotContain` fail when there is one. `WithCorrelationId` and `WhereMessage` leave out those they do not match; `IgnoringUnreadableMessages()` ignores them all.
- A message that was never meant to be read, such as one from an untyped RabbitMQ binding, has no type. No assertion for a type sees it.
- `VerifyAsync` returns the matching payloads.
- A failure lists the observed types, routes and correlation IDs. Bodies are left out because they may be sensitive.

## Eventual assertions

`Eventually.That(check)` repeats `check` until it returns `true`. An exception counts as "not yet", and the last one is reported on timeout. The check must not change anything.

To have the failure say what was there instead, give the value and what is expected of it separately:

```csharp
await Eventually
    .That(token => CountOrdersAsync(token), count => count == 0)
    .VerifyAsync(cancellationToken);
// Waited 00:00:10 for the condition to become true, checking 96 time(s). The last value was 2.
```

The value is printed in test output, so observe a count or a status rather than personal data. A lazy sequence is not read again for the message; return a list, for example with `ToList()`, to see its items.

## Checking that nothing changes

`Consistently.That(check)` is for the opposite: something that must **not** happen, such as rows that a refused request leaves in place.

```csharp
await Consistently
    .That(async token => await CountOrdersAsync(token) == 3)
    .DescribedAs("the orders to remain")
    .For(TimeSpan.FromSeconds(2))
    .VerifyAsync(cancellationToken);
```

It checks at once, then every 100 ms, and once more when the period has passed. It fails on the first check that returns `false` or throws. `For` is required and the whole period is always used. It cannot see what happens between checks or afterwards.

## Sharing an environment

Containers take seconds to start. Choose how widely to share them:

```csharp
// One environment for several test classes. Tests in a collection do not run in parallel.
[CollectionDefinition("orders")]
public sealed class OrderCollection : ICollectionFixture<OrderFixture>;
```

Mark each class with `[Collection("orders")]` instead of `IClassFixture<OrderFixture>`. For one environment per test, skip the fixture and use `await using var environment = await IntegrationEnvironment.CreateBuilder()...BuildAndStartAsync(cancellationToken);`.

When tests share a database, reset it between tests with `ResetAsync` and keep those tests in one collection. When they share a broker, filter assertions by something unique to the test.
