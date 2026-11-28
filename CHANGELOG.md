# Changelog

Versions follow [semantic versioning](https://semver.org). Below 1.0, a minor version may change the public API.

## 0.2.0 (unreleased)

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
