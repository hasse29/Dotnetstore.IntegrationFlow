# MassTransit

`Dotnetstore.IntegrationFlow.MassTransit` records what a MassTransit bus publishes and consumes, using MassTransit's own observers. The event assertions work on its logs.

It supports **MassTransit v8** only. v9 is commercially licensed and is not supported; the package limits the dependency to `[8.5.12, 9.0.0)`. Support for v8 from its maintainers ends on December 31, 2026.

## Use

Create an observer, and connect it to the application under test. With `WebApplicationFactory`:

```csharp
var bus = new MassTransitObserver();

var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
{
    web.UseSetting("ConnectionStrings:RabbitMq", rabbit.ConnectionString);
    web.ConfigureTestServices(services =>
    {
        services.AddMassTransitObserver(bus);

        // Consumers must be listening before a test sends its first request.
        services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
    });
});
```

Then assert:

```csharp
await bus.Consumed.ShouldContain<OrderSubmitted>()
    .Where(order => order.OrderId == orderId)
    .VerifyAsync(cancellationToken);
```

Dispose the observer after the application. The complete version is in the [tests of the sample](../../tests/Dotnetstore.IntegrationFlow.MassTransit.Tests/SampleTests.cs), for the [sample application](../../samples/MassTransitOrders).

## The logs

| Log | An entry means |
|---|---|
| `Published` | The bus published the message, including the `Fault<T>` events MassTransit publishes itself |
| `Consumed` | One consumer finished successfully; two consumers give two entries |
| `Faulted` | Handling failed after any retries, or the message could not be read |

`ConsumerName` names the consumer and `Failure` holds the exception:

```csharp
await bus.Faulted.ShouldContain<OrderSubmitted>()
    .WhereMessage(message => message.Failure is InvalidOperationException)
    .VerifyAsync(cancellationToken);
```

`Published` is not proof of delivery. Entries in one log are not ordered relative to another: a consumer can start before the publish is recorded.

## Limitations

- Only a bus **in the test process** is observed.
- **Sent** messages are recorded when consumed, but not in `Published`.
- **Retries are not counted.** MassTransit's observers report a failure once, after the last attempt. Count attempts in the application if you need to.
- `CorrelationId` is MassTransit's correlation ID. `CausationId` is not set.
- Tested with the RabbitMQ and in-memory transports. Multiple buses, the MassTransit test harness and the transactional outbox are untested.

## Do not read MassTransit messages with the RabbitMQ observer

MassTransit wraps each message in an envelope. `rabbit.Messages.ObserveAsync(o => o.Bind<T>(...))` does not read it: from 0.2.0 such a message is recorded with a `PayloadError`. Version 0.1.0 could return an object with default values instead. Use this adapter for MassTransit messages.
