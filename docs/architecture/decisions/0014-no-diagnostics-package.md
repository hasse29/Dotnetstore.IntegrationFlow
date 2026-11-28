# 0014. No separate diagnostics package

**Status:** Accepted (2026-11-28)

## Context

The specification lists IntegrationFlow.Diagnostics, and ADR 0008 reduced it to OpenTelemetry wiring. That wiring is one AddSource and one AddMeter call.

## Decision

Do not create the package. Core publishes the source and meter names in IntegrationFlowDiagnostics; the documentation shows the two calls.

## Consequences

One package fewer to version and no OpenTelemetry dependency. There is no WithDiagnostics() builder method. The package can be added later without breaking anything.
