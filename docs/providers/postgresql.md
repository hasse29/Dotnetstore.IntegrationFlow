# PostgreSQL

Package: `Dotnetstore.IntegrationFlow.PostgreSql`. Requires a Docker engine that runs Linux containers.

## Add it to an environment

```csharp
using Dotnetstore.IntegrationFlow;
using Dotnetstore.IntegrationFlow.PostgreSql;

await using var environment = await IntegrationEnvironment
    .CreateBuilder()
    .WithPostgreSql(options =>
    {
        options.Database = "integration";
        options.Username = "postgres";
        options.Password = "postgres";
    })
    .BuildAndStartAsync(cancellationToken);

var postgres = environment.GetResource<PostgreSqlResource>();
var connectionString = postgres.ConnectionString;
```

| Option | Default |
|---|---|
| `Image` | `postgres:18.7-alpine` |
| `Database` | `integration` |
| `Username` | `postgres` |
| `Password` | `postgres` |
| `Readiness` | probe every 500 ms for up to 60 s |

The resource is named `postgresql`. Use `WithPostgreSql("name", ...)` for more than one, and `GetResource<PostgreSqlResource>("name")` to get it.

The server is ready when a real connection can run a query. The host port is chosen at random, so environments can run side by side. The connection string contains the password: do not log it.

## Schema and migrations

The database starts empty. Create the schema after startup with your own migration tool, for example by running EF Core migrations against `postgres.ConnectionString`.

## Reset data

```csharp
await postgres.ResetAsync(cancellationToken);

await postgres.ResetAsync(options =>
{
    options.ExcludedTables.Add("Countries");
    options.ExcludedSchemas.Add("reference");
    options.RestartSequences = true;
}, cancellationToken);
```

Reset deletes rows with [Respawn](https://github.com/jbogard/Respawn) in one transaction. Tables and schemas are kept.

- **Entity Framework's `__EFMigrationsHistory` is kept** (since 0.5.0), so that migrations can still be applied. To delete it too, call `options.ExcludedTables.Remove("__EFMigrationsHistory")`.
- **Everything else is deleted**, including seed data. If you use another migration tool, or a custom history table name, exclude that table. Libraries that store their state in the database, such as Wolverine, may need their schema excluded.
- `ExcludedTables` takes `table` (any schema) or `schema.table`. Names that contain a dot are not supported.
- Names are case-sensitive and must match the catalog. Unquoted identifiers are stored in lower case.
- `IncludedSchemas` limits the reset to those schemas.
- Sequences keep their values unless `RestartSequences` is set.
- A reset with no matching table throws `InvalidOperationException`, which usually means migrations have not run.
- The table list is read on every reset, so later schema changes are picked up.

## More databases

To give each test a database of its own on the same server:

```csharp
var database = await postgres.CreateDatabaseAsync($"test_{Guid.NewGuid():N}", cancellationToken);

// Start your application with database.ConnectionString, then if needed:
await database.ResetAsync(cancellationToken);
```

The database is empty and exists until the server is stopped. A name can be at most 63 bytes. Creating a name that exists fails.

## Transactions and parallel tests

- Reset affects everyone using the database. Tests that share a database and reset it must not run in parallel; tests with their own databases can. With xUnit, put them in one collection.
- Do not reset while the application under test is still writing. A reset can then block on its locks, or leave rows behind that are written after it.
- Reset is not a transaction rollback. Changes outside table rows, such as new tables or altered settings, remain.

If this strategy does not fit, use `ConnectionString` and reset the database your own way.
