# Wolverine

Package: `Dotnetstore.IntegrationFlow.Wolverine`, for [Wolverine](https://wolverinefx.net) 6. It observes Wolverine inside the application under test, whichever transport it uses.

## Connect an observer

Register the observer where the test configures the application. The application's own Wolverine setup is not changed.

```csharp
using Dotnetstore.IntegrationFlow;
using Dotnetstore.IntegrationFlow.Testing;
using Dotnetstore.IntegrationFlow.Wolverine;

using var observer = new WolverineObserver();

await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    builder.ConfigureTestServices(services => services.AddWolverineObserver(observer)));
```

With a host you build yourself, call `builder.Services.AddWolverineObserver(observer)` before `Build`.

## Assert

```csharp
await observer.Sent.ShouldContain<OrderCreated>()
    .Where(message => message.OrderId == orderId)
    .VerifyAsync(cancellationToken);

await observer.Handled.ShouldContain<OrderCreated>()
    .Where(message => message.OrderId == orderId)
    .VerifyAsync(cancellationToken);

// A refused request publishes nothing.
await observer.Sent.ShouldNotContain<OrderCreated>()
    .Within(TimeSpan.FromSeconds(2))
    .VerifyAsync(cancellationToken);
```

| Log | An entry means |
|---|---|
| `Sent` | The message was put on a local queue or handed to a transport |
| `Handled` | It was handled successfully, also if that took retries |
| `Failed` | Wolverine gave up on it; `Failure` says why |

Sent is not handled, and handled is not "the effect is visible to others". To check the effect, use [`Eventually`](../getting-started/first-test.md#eventual-assertions).

With a transactional outbox, a message appears in `Sent` when the outbox releases it, not when your code publishes it.

## What it does not see

- `InvokeAsync`, which handles a message without a queue.
- Published messages that nothing is subscribed to.
- Retries as separate entries.
- Handlers by name: a message with several handlers is recorded as a message.
- Other processes. Only the application the observer is registered in is observed.
- The raw body. `ObservedMessage.Body` is always empty.

## Limits

- It uses Wolverine's wire tap on every endpoint. A wire tap your application has configured is replaced while the observer is registered.
- One observer for each application. Registering a second one throws.
- Tested with local queues, durable local queues with the Entity Framework outbox on PostgreSQL, Wolverine's TCP transport and RabbitMQ. Other transports and scheduled messages are not covered by tests.
