# Dotnetstore.IntegrationFlow

Integration testing for distributed .NET applications. Test the entire flow, not just the individual components.

Start real infrastructure, observe messages and wait for results, without sleeps.

**Status: early development. Nothing is published to NuGet yet.**

## Example

```csharp
await using var environment = await IntegrationEnvironment
    .CreateBuilder()
    .WithPostgreSql()
    .WithRabbitMq(options => options.Map<OrderCreated>("orders", "order.created"))
    .BuildAndStartAsync(cancellationToken);

// ...start your application with the two connection strings...

var rabbit = environment.GetResource<RabbitMqResource>();
await using var observer = await rabbit.Messages.ObserveAsync(o => o.Bind<OrderCreated>(), cancellationToken);

await client.PostAsJsonAsync("/orders", new NewOrder("keyboard", 1), cancellationToken);

await observer.ShouldContain<OrderCreated>()
    .Within(TimeSpan.FromSeconds(10))
    .VerifyAsync(cancellationToken);
```

[Your first integration test](docs/getting-started/first-test.md) has the complete, runnable version with an xUnit fixture.

## What is included

| Project | Provides |
|---|---|
| `Core` | Contracts for environments, resources and messages |
| `Engine` | Dependency graph, parallel startup, readiness, cleanup |
| `PostgreSql` | PostgreSQL container and data reset |
| `RabbitMQ` | RabbitMQ container, publishing and message observation |
| `Testing` | Event assertions and eventual assertions |
| `Testing.Xunit` | xUnit v3 fixture |

Project names start with `Dotnetstore.IntegrationFlow.`. Not included yet: MassTransit, SQL Server, tracing and metrics.

## Build and test

Requires the .NET 10 SDK. The container tests also need Docker with Linux containers.

```sh
dotnet build
dotnet test
```

Without Docker: `dotnet test --filter-not-trait "Category=Docker" --ignore-exit-code 8`.

## Documentation

- [Your first integration test](docs/getting-started/first-test.md)
- [PostgreSQL](docs/providers/postgresql.md)
- [RabbitMQ](docs/providers/rabbitmq.md)
- [Writing a resource](docs/providers/writing-a-resource.md)
- [Sample application](samples/OrderWorkflow)
- [Implementation plan](docs/architecture/implementation-plan.md) and [decisions](docs/architecture/decisions/)

## License

[MIT](LICENSE)
