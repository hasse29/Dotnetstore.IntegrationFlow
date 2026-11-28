# Dotnetstore.IntegrationFlow

Integration testing for distributed .NET applications. Test the entire flow, not just the individual components.

**Status: early development. Nothing is published to NuGet.**

| Part | State |
|---|---|
| Core contracts | Implemented |
| Engine: dependency graph, parallel startup, readiness, cleanup | Implemented |
| PostgreSQL and RabbitMQ providers | Not started |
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

Requires the .NET 10 SDK.

```sh
dotnet build
dotnet test
```

## Documentation

- [Implementation plan](docs/architecture/implementation-plan.md)
- [Architecture decisions](docs/architecture/decisions/)

## License

[MIT](LICENSE)
