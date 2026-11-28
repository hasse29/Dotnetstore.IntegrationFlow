# SQL Server

Package: `Dotnetstore.IntegrationFlow.SqlServer`. Requires a Docker engine that runs Linux containers on x64.

## Add it to an environment

```csharp
using Dotnetstore.IntegrationFlow;
using Dotnetstore.IntegrationFlow.SqlServer;

await using var environment = await IntegrationEnvironment
    .CreateBuilder()
    .WithTimeout(TimeSpan.FromMinutes(10))
    .WithSqlServer(options => options.AcceptEula = true)
    .BuildAndStartAsync(cancellationToken);

var sqlServer = environment.GetResource<SqlServerResource>();
var connectionString = sqlServer.ConnectionString;
```

## License

SQL Server is not open source. Setting `AcceptEula = true` accepts [Microsoft's license terms](https://go.microsoft.com/fwlink/?linkid=857698) for the container, and nothing starts without it. The container runs the Developer edition, which is licensed for development and testing only.

## Options

| Option | Default |
|---|---|
| `AcceptEula` | `false`; must be set to `true` |
| `Image` | `mcr.microsoft.com/mssql/server:2025-CU11-ubuntu-24.04` |
| `Database` | `integration`, created at startup |
| `Password` | `Integration!Passw0rd` |
| `Readiness` | probe every 500 ms for up to 60 s |

The administrator is always `sa`. The password needs at least 8 characters from three of: upper case, lower case, digits and symbols.

The resource is named `sqlserver`. Use `WithSqlServer("name", ...)` for more than one, and `GetResource<SqlServerResource>("name")` to get it.

The server is ready when a real connection can run a query. The host port is chosen at random. The connection string contains the password, so do not log it. It sets `TrustServerCertificate=True`, because the container's certificate is self-signed.

## Startup time

The image is large. The environment's startup timeout, two minutes by default, includes downloading it, so raise it with `WithTimeout` or pull the image beforehand, for example in a CI step:

```sh
docker pull mcr.microsoft.com/mssql/server:2025-CU11-ubuntu-24.04
```

A server also needs noticeably more memory than the other containers. Share one between tests where you can.

## Schema and migrations

The database starts empty. Create the schema after startup with your own migration tool, for example by running EF Core migrations against `sqlServer.ConnectionString`.

## Reset data

```csharp
await sqlServer.ResetAsync(cancellationToken);

await sqlServer.ResetAsync(options =>
{
    options.ExcludedTables.Add("Countries");
    options.ExcludedSchemas.Add("reference");
    options.RestartIdentities = true;
}, cancellationToken);
```

Reset deletes rows with [Respawn](https://github.com/jbogard/Respawn) in one transaction. Tables and schemas are kept.

- **Entity Framework's `__EFMigrationsHistory` is kept** (since 0.5.0), so that migrations can still be applied. To delete it too, call `options.ExcludedTables.Remove("__EFMigrationsHistory")`.
- **Everything else is deleted**, including seed data. If you use another migration tool, or a custom history table name, exclude that table. Libraries that store their state in the database, such as Wolverine, may need their schema excluded.
- `ExcludedTables` takes `table` (any schema) or `schema.table`. Names that contain a dot are not supported.
- `IncludedSchemas` limits the reset to those schemas.
- Identity columns continue where they were unless `RestartIdentities` is set. Sequences are never restarted.
- Temporal tables are emptied, but their history tables are left alone: SQL Server does not allow deleting from them. Deleting the current rows adds them to the history.
- A reset with no matching table throws `InvalidOperationException`, which usually means migrations have not run.
- The table list is read on every reset, so later schema changes are picked up.

## More databases

To give each test a database of its own on the same server:

```csharp
var database = await sqlServer.CreateDatabaseAsync($"test_{Guid.NewGuid():N}", cancellationToken);

// Start your application with database.ConnectionString, then if needed:
await database.ResetAsync(cancellationToken);
```

The database is empty and exists until the server is stopped. Creating a name that exists fails.

## Transactions and parallel tests

- Reset affects everyone using the database. Tests that share a database and reset it must not run in parallel; tests with their own databases can. With xUnit, put them in one collection.
- Do not reset while the application under test is still writing.
- Reset is not a transaction rollback. Changes outside table rows, such as new tables or altered settings, remain.

If this strategy does not fit, use `ConnectionString` and reset the database your own way.
