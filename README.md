# Dotnetstore.IntegrationFlow

Integration testing for distributed .NET applications. Test the entire flow, not just the individual components.

Start real infrastructure, observe messages and wait for results, without sleeps.

**Status: early development. Versions below 1.0 may change the public API.**

## Installation

The packages are on NuGet and target .NET 10 and .NET 11:

```sh
dotnet add package Dotnetstore.IntegrationFlow.Testing.Xunit
dotnet add package Dotnetstore.IntegrationFlow.PostgreSql
dotnet add package Dotnetstore.IntegrationFlow.RabbitMQ
```

The first one brings the engine and the assertions with it. Without it, add `Dotnetstore.IntegrationFlow.Engine`.

For SQL Server, add `Dotnetstore.IntegrationFlow.SqlServer` (see [SQL Server](docs/providers/sqlserver.md)).

To observe a MassTransit v8 application, also add `Dotnetstore.IntegrationFlow.MassTransit` (see [MassTransit](docs/providers/masstransit.md)). For a Wolverine application, add `Dotnetstore.IntegrationFlow.Wolverine` (see [Wolverine](docs/providers/wolverine.md)).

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
| `SqlServer` | SQL Server container and data reset |
| `RabbitMQ` | RabbitMQ container, publishing and message observation |
| `MassTransit` | Observation of published, consumed and faulted messages (MassTransit v8) |
| `Wolverine` | Observation of sent, handled and failed messages (Wolverine 6) |
| `Testing` | Event, eventual and consistency assertions |
| `Testing.Xunit` | xUnit v3 fixture |

Project names start with `Dotnetstore.IntegrationFlow.`.

## Build and test

Requires the .NET 11 SDK and the .NET 10 runtime, because every project targets both. The container tests also need Docker with Linux containers.

```sh
dotnet build
dotnet test
```

Without Docker: `dotnet test --filter-not-trait "Category=Docker" --ignore-exit-code 8`.

## Documentation

- [Your first integration test](docs/getting-started/first-test.md)
- [PostgreSQL](docs/providers/postgresql.md)
- [SQL Server](docs/providers/sqlserver.md)
- [RabbitMQ](docs/providers/rabbitmq.md)
- [MassTransit](docs/providers/masstransit.md)
- [Wolverine](docs/providers/wolverine.md)
- [Writing a resource](docs/providers/writing-a-resource.md)
- [Environment lifecycle](docs/concepts/lifecycle.md)
- [Diagnostics](docs/concepts/diagnostics.md)
- Sample applications: [order workflow](samples/OrderWorkflow), [MassTransit](samples/MassTransitOrders)
- [Implementation plan](docs/architecture/implementation-plan.md) and [decisions](docs/architecture/decisions/)

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Report vulnerabilities as described in [SECURITY.md](SECURITY.md). Changes are listed in [CHANGELOG.md](CHANGELOG.md).

## License

[MIT](LICENSE)
