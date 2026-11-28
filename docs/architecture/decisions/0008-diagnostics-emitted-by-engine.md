# 0008. The engine emits diagnostics

**Status:** Accepted (2026-11-28)

## Context

The engine cannot emit telemetry through an optional package it does not reference.

## Decision

The engine emits ILogger, ActivitySource and Meter data. A later Diagnostics package only adds OpenTelemetry wiring.

## Consequences

Logging, ActivitySource and Meter are implemented. The later package mentioned above was dropped by [ADR 0014](0014-no-diagnostics-package.md).
