# Diagnostics

Logs, traces and metrics use the standard .NET APIs. Nothing is collected unless something listens.

## Logs

Pass a logger factory to the environment. Without one, nothing is logged.

```csharp
builder.WithLoggerFactory(loggerFactory);
```

## OpenTelemetry

No extra IntegrationFlow package is needed: subscribe to the source and meter by name. With the `OpenTelemetry` packages and an exporter of your choice:

```csharp
using Dotnetstore.IntegrationFlow;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

using var traces = Sdk.CreateTracerProviderBuilder()
    .AddSource(IntegrationFlowDiagnostics.ActivitySourceName)
    .AddConsoleExporter()
    .Build();

using var metrics = Sdk.CreateMeterProviderBuilder()
    .AddMeter(IntegrationFlowDiagnostics.MeterName)
    .AddConsoleExporter()
    .Build();
```

## Traces

| Activity | Notes |
|---|---|
| `environment.start`, `environment.stop` | |
| `resource.start` | Includes readiness; child of `environment.start` |
| `resource.readiness`, `resource.stop` | |
| `assertion` | Event, order, eventual and consistency assertions |

Resource activities carry `integrationflow.resource.name`. Failures set the error status and, for resources, `error.type`.

## Metrics

| Instrument | Unit | Tags |
|---|---|---|
| `integrationflow.environment.start.duration` | s | `outcome` |
| `integrationflow.resource.start.duration` | s | resource name |
| `integrationflow.resource.readiness.duration` | s | resource name |
| `integrationflow.assertion.duration` | s | `kind`, `outcome` |
| `integrationflow.resource.failures` | count | resource name, `operation` |
| `integrationflow.timeouts` | count | `kind` |
| `integrationflow.messages.observed` | count | `integrationflow.observation`, `error.type` |

## What is left out

Traces and metrics never include exception messages, connection strings, message bodies or the descriptions you give assertions. Logs from the environment and the containers can include exception messages, so treat them as you treat other test output.

`integrationflow.observation` is `broker` for the RabbitMQ observer, and `published`, `consumed`, `faulted`, `attempt` or `outbox` for the MassTransit logs, and `sent`, `handled` or `failed` for the Wolverine logs. Names of exchanges and queues are not recorded.
