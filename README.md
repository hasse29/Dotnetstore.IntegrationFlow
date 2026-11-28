# Dotnetstore.IntegrationFlow

Integration testing for distributed .NET applications. Test the entire flow, not just the individual components.

**Status: early development. Nothing is published to NuGet.**

| Part | State |
|---|---|
| Core contracts | Implemented |
| Engine: dependency graph, parallel startup, readiness, cleanup | Implemented |
| PostgreSQL provider with data reset | Implemented |
| RabbitMQ provider: publishing and message observation | Implemented |
| Event assertions and xUnit adapter | Not started |

## What works today

You can orchestrate your own resources by implementing `IIntegrationResource`:

```csharp
await using var environment = await IntegrationEnvironment
    .CreateBuilder()
    .WithTimeout(TimeSpan.FromMinutes(2))
    .AddResource("database", context => new MyDatabaseResource(context))
    .AddResource("api", context => new MyApiResource(context)) // Dependencies: ["database"]
    .BuildAndStartAsync(cancellationToken);

var database = environment.GetResource<MyDatabaseResource>();
```

`MyDatabaseResource` and `MyApiResource` are your own classes. See [Writing a resource](docs/providers/writing-a-resource.md).

## Build and test

Requires the .NET 10 SDK. The container tests also need Docker; skip them with `dotnet test --filter-not-trait "Category=Docker" --ignore-exit-code 8`.

```sh
dotnet build
dotnet test
```

## Documentation

- [PostgreSQL provider](docs/providers/postgresql.md)
- [RabbitMQ provider](docs/providers/rabbitmq.md)
- [Implementation plan](docs/architecture/implementation-plan.md)
- [Architecture decisions](docs/architecture/decisions/)

## License

[MIT](LICENSE)
