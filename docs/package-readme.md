# Dotnetstore.IntegrationFlow

Integration testing for distributed .NET applications: start real infrastructure, observe messages and wait for results, without sleeps.

This package is part of a set. Start with the [documentation](https://github.com/hasse29/Dotnetstore.IntegrationFlow#readme) and [your first integration test](https://github.com/hasse29/Dotnetstore.IntegrationFlow/blob/main/docs/getting-started/first-test.md).

| Package | Provides |
|---|---|
| `Dotnetstore.IntegrationFlow.Core` | Contracts for environments, resources and messages |
| `Dotnetstore.IntegrationFlow.Engine` | Orchestration: dependencies, startup, readiness, cleanup |
| `Dotnetstore.IntegrationFlow.PostgreSql` | PostgreSQL container and data reset |
| `Dotnetstore.IntegrationFlow.SqlServer` | SQL Server container and data reset |
| `Dotnetstore.IntegrationFlow.RabbitMQ` | RabbitMQ container, publishing and message observation |
| `Dotnetstore.IntegrationFlow.MassTransit` | Observation of MassTransit v8 buses |
| `Dotnetstore.IntegrationFlow.Wolverine` | Observation of Wolverine messages |
| `Dotnetstore.IntegrationFlow.Testing` | Event and eventual assertions |
| `Dotnetstore.IntegrationFlow.Testing.Xunit` | xUnit v3 fixture |

Versions below 1.0 may change the public API. MIT licensed.
