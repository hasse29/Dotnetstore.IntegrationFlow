# Changelog

Versions follow [semantic versioning](https://semver.org). Below 1.0, a minor version may change the public API.

## 0.9.0 (2026-12-11)

- The `Wolverine` package now observes Wolverine 7 (`[7.0.1, 8.0.0)`); Wolverine 6 is no longer supported.
- Dependencies updated: Npgsql 11, Microsoft.Data.SqlClient 8, Microsoft.Extensions.Logging.Abstractions 11. MassTransit stays on v8 because v9 is commercial.

## 0.8.0 (2026-12-09)

- Every package now targets .NET 11 as well as .NET 10. Building the repository needs the .NET 11 SDK.

## 0.7.0 (2026-11-29)

- The `OrderWorkflow` sample passes the delivery's cancellation token when it acknowledges a message. The packages did not change.

## 0.6.0 (2026-11-29)

- New package `Dotnetstore.IntegrationFlow.Wolverine`: observes the messages Wolverine 6 sends, handles and fails.
- `Eventually.That(observe, isExpected)` reports the last observed value when it times out.

Fixes for assertions that could pass when they should have failed. A test that now fails may have been passing for the wrong reason:

- **Changed:** `ShouldNotContain` and `Exactly` fail when the log has a message that could not be read, because it may be a match. `WithCorrelationId` and `WhereMessage` leave out the ones they do not match, and `IgnoringUnreadableMessages()` ignores them all.
- RabbitMQ: a message that matched only an untyped binding could be read as the type of another binding on the same exchange.
- RabbitMQ: a message that arrived through an exchange-to-exchange binding was not deserialized, and had no `PayloadError`.
- MassTransit: a `Faulted` entry for a message that never reached a consumer now has a `PayloadError`.

Also fixed: when both `OnStartedAsync` and `OnStoppingAsync` threw, the xUnit fixture reported only the second error. It now throws an `AggregateException` with both.

## 0.5.0 (2026-11-29)

- **Changed:** reset now keeps the rows of Entity Framework's `__EFMigrationsHistory`, in PostgreSQL and SQL Server. Before, a default reset deleted them and the next migration failed. Remove the name from `ExcludedTables` to get the old behavior.
- `CreateDatabaseAsync` on both database resources creates more databases on the same server, each with its own `ResetAsync`.
- `Consistently.That(...).For(...)` checks that state stays unchanged for a period.
- Fixed: the SQL Server provider called itself PostgreSQL in its documentation comment, in one error message and in one log message.

## 0.4.0 (2026-11-28)

- New package `Dotnetstore.IntegrationFlow.SqlServer`: a SQL Server container with data reset. It requires accepting Microsoft's license with `AcceptEula`.

## 0.3.0 (2026-11-28)

- `MassTransitObserver` has `Attempts`, one entry per consumer run, and `OutboxDelivered`, what the Entity Framework outbox delivers.
- Observed messages are counted in the `integrationflow.messages.observed` metric.
- Fixed: with delayed or scheduled redelivery, `Consumed` also had an entry for each delivery on which the consumer threw. MassTransit reports its redelivery filter as a consumer; those reports are now skipped.

## 0.2.0 (2026-11-28)

- New package `Dotnetstore.IntegrationFlow.MassTransit` for MassTransit v8.
- `ObservedMessage` has `ConsumerName` and `Failure`.

Behavior changes in RabbitMQ observation. Version 0.1.0 could read a mismatched body as an object with default values, so that a test passed or failed for the wrong reason. Such messages now have a `PayloadError`:

- A body lacking a constructor parameter of the bound type. To read leniently again, set `SerializerOptions = JsonSerializerOptions.Web`.
- A MassTransit envelope.
- A body that is just `null`.

## 0.1.0 (2026-11-28)

First version.

- Environment orchestration with dependencies, parallel startup, readiness and cleanup.
- PostgreSQL container with data reset.
- RabbitMQ container with publishing and message observation.
- Event, ordering and eventual assertions.
- xUnit v3 fixture.
- Traces and metrics.
