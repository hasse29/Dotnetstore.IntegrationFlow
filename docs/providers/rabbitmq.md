# RabbitMQ

Package: `Dotnetstore.IntegrationFlow.RabbitMQ`. Requires a Docker engine that runs Linux containers.

## Add it to an environment

```csharp
using Dotnetstore.IntegrationFlow;
using Dotnetstore.IntegrationFlow.RabbitMQ;

await using var environment = await IntegrationEnvironment
    .CreateBuilder()
    .WithRabbitMq(options => options.Map<OrderCreated>("orders", "order.created"))
    .BuildAndStartAsync(cancellationToken);

var rabbit = environment.GetResource<RabbitMqResource>();
var connectionString = rabbit.ConnectionString; // give this to your application
```

| Option | Default |
|---|---|
| `Image` | `rabbitmq:4.4.1-alpine`, or the `-management-alpine` variant |
| `Username`, `Password` | `integration` |
| `VirtualHost` | `/` |
| `EnableManagementPlugin` | `false`; when `true`, see `ManagementUri` |
| `SerializerOptions` | `JsonSerializerOptions.Web` (camel case), requiring constructor parameters |
| `Readiness` | probe every 500 ms for up to 60 s |

`Map<T>` states where a type is published, so publishing and observing need not repeat it.

## Observe, then act

```csharp
await rabbit.Messages.DeclareExchangeAsync("orders", cancellationToken: cancellationToken);

// Bound when this returns. Open it before the action under test.
await using var observer = await rabbit.Messages.ObserveAsync(o => o.Bind<OrderCreated>(), cancellationToken);

await rabbit.Messages.PublishAsync(new OrderCreated(42), cancellationToken); // or call your application

using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
timeout.CancelAfter(TimeSpan.FromSeconds(10));

await foreach (var message in observer.ReadAllAsync(timeout.Token))
{
    if (message.Payload is OrderCreated { OrderId: 42 })
    {
        break;
    }
}
```

The testing package replaces this loop with [event assertions](../getting-started/first-test.md#event-assertions).

- **A message published before the observer exists is never seen.**
- Each observer has its own queue. It takes nothing from application queues, and several observers each see everything.
- Reading does not remove messages. Every `ReadAllAsync` call starts from the first one.
- Order is the order of arrival in that observer's queue. Nothing is claimed across observers.
- If observation breaks, for example because the broker stops, `ReadAllAsync` throws instead of ending quietly.
- The log is kept in memory and is not limited.

## Exchanges

An observer can only bind to an exchange that exists. Either let your application start and declare it, or declare it in the test with the **same** type and arguments as the application. A mismatch makes the later declaration fail.

The default exchange (publishing straight to a queue) cannot be observed.

## What a result does and does not prove

| Event | Can you tell? |
|---|---|
| Published (the broker accepted it) | Yes: `PublishAsync` waits for the confirmation |
| Routed to some queue | Yes, but that queue may be an observer's |
| Routed to your application's queue | **No** |
| Delivered to or processed by a consumer | **No**: check the effects, such as database rows |

`PublishAsync` fails when no queue is bound for a message. An open observer is such a queue, so a successful publish does **not** show that your application's binding exists. Set `RequireRouting = false` to publish without any queue.

## Metadata

```csharp
await rabbit.Messages.PublishAsync(
    new OrderCreated(42),
    options =>
    {
        options.CorrelationId = "checkout-17";
        options.CausationId = "command-3";
        options.Headers["tenant"] = "north";
    },
    cancellationToken);
```

The correlation ID uses the AMQP property. The causation ID uses a header named `causation-id`; this is a convention of this library, not a standard. A message ID is generated unless you set one.

Observers share a broker, so filter by correlation ID when tests run in parallel.

## Message types

Bodies are read as JSON. When one observer has several bindings on the same exchange, the routing key decides which type to use, matched as a topic exchange would. A message that matches only an untyped binding is not deserialized. If no binding on the exchange matches the key, as with a fanout or headers exchange, the one type bound there is used. A message that arrived through an exchange-to-exchange binding carries the name of the exchange it was published to, so its type is decided by the routing key across all bindings. If the type cannot be decided, `Payload` is null and `PayloadError` says why. A body that cannot be read is recorded the same way, and observation continues.

**A body that does not fit is an error, within limits.** A body lacking a constructor parameter of the type is reported, which covers records. Two cases are still accepted:

- A class with settable properties, which keeps its default values.
- Extra fields, which are ignored, so that publishers can add fields.

A publisher that leaves fields out, for example nulls, now fails this check. Give the parameter a default value, or restore lenient reading:

```csharp
options.SerializerOptions = JsonSerializerOptions.Web;
```

MassTransit envelopes are recognized by their content type and reported as errors. Use the [MassTransit adapter](masstransit.md) for them.

## Records for these examples

```csharp
public sealed record OrderCreated(int OrderId);
```
