# MassTransit

`Dotnetstore.IntegrationFlow.MassTransit` records what a MassTransit bus publishes and consumes, using MassTransit's own observers. The event assertions work on its logs.

It supports **MassTransit v8** only. v9 is commercially licensed and is not supported; the package limits the dependency to `[8.5.12, 9.0.0)`.

## After December 31, 2026

Support for v8 from its maintainers ends on that date.

- The adapter stays, tested against the v8 version named in the repository's `Directory.Packages.props`.
- Problems in MassTransit itself, including security vulnerabilities, will not be fixed upstream, and this library cannot fix them.
- Applications on v9 cannot use the adapter.

See [ADR 0018](../architecture/decisions/0018-masstransit-v8-after-end-of-support.md).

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
| `Faulted` | Handling failed after any retries, or the message could not be read. In the second case there is no `Payload`, only a `PayloadError` |
| `Attempts` | A consumer ran once, whether or not it threw; retries and redeliveries each give an entry |
| `OutboxDelivered` | The Entity Framework outbox handed a message to the transport |

`ConsumerName` names the consumer and `Failure` holds the exception:

```csharp
await bus.Faulted.ShouldContain<OrderSubmitted>()
    .WhereMessage(message => message.Failure is InvalidOperationException)
    .VerifyAsync(cancellationToken);
```

## Retries

Wait for the outcome, then count the attempts:

```csharp
await bus.Faulted.ShouldContain<OrderSubmitted>().VerifyAsync(cancellationToken);

Assert.Equal(3, bus.Attempts.Messages.Count(attempt => attempt.ConsumerName == typeof(ReserveStockConsumer).FullName));
```

This works whether retry is configured on the bus, the endpoint or the consumer.

## The Entity Framework outbox

Messages that go through the outbox are not in `Published`. `OutboxDelivered` records them when the outbox delivers them, which for publishers is after `SaveChanges`:

```csharp
await publishEndpoint.Publish(new OrderSubmitted(orderId, 1), cancellationToken);

await bus.OutboxDelivered.ShouldNotContain<OrderSubmitted>()
    .Within(TimeSpan.FromSeconds(1))
    .VerifyAsync(cancellationToken);

await dbContext.SaveChangesAsync(cancellationToken);

await bus.OutboxDelivered.ShouldContain<OrderSubmitted>()
    .Where(order => order.OrderId == orderId)
    .VerifyAsync(cancellationToken);
```

An absence only covers the time you wait, and the outbox delivers on its own schedule, so choose a window longer than its `QueryDelay`.

The message is read back from the stored envelope. With a non-default serializer, a generic message type or a custom message URN, the entry has a `PayloadError` and no `Payload`.

The **in-memory** outbox needs nothing special: its messages appear in `Published` when they are actually sent, and not at all if the consumer fails.

## Notes

`Published` is not proof of delivery. Entries in one log are not ordered relative to another: a consumer can start before the publish is recorded.

## Limitations

- Only a bus **in the test process** is observed.
- **Sent** messages are recorded when consumed, but not in `Published`.
- `Attempts` covers consumers on endpoints created by `ConfigureEndpoints`. Endpoints you configure yourself with `ReceiveEndpoint`, sagas and handlers are not counted.
- `CorrelationId` is MassTransit's correlation ID. `CausationId` is not set.
- Tested with the RabbitMQ and in-memory transports. The outbox is tested with PostgreSQL. Multiple buses and the MassTransit test harness are untested.

## Do not read MassTransit messages with the RabbitMQ observer

MassTransit wraps each message in an envelope. `rabbit.Messages.ObserveAsync(o => o.Bind<T>(...))` does not read it: from 0.2.0 such a message is recorded with a `PayloadError`. Version 0.1.0 could return an object with default values instead. Use this adapter for MassTransit messages.
