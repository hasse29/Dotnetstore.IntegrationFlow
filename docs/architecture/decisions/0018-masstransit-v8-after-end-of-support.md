# 0018. MassTransit v8 after its end of support

**Status:** Accepted (2026-11-28)

## Context

Upstream support for MassTransit v8 ends on 2026-12-31. v9 is commercial and needs a license key for development, testing and CI (see [ADR 0016](0016-masstransit-v8-and-observers.md)). The adapter depends on MassTransit behavior: its observer and filter interfaces, the name of its redelivery filter, and the envelope the Entity Framework outbox stores.

## Decision

Keep the adapter on v8, with the range `[8.5.12, 9.0.0)`. Do not add v9 support now. Where possible, refer to MassTransit types rather than their names, and keep a test for each behavior relied on. Reconsider if a vulnerability in v8 affects users of the adapter, if v8 stops working on a supported .NET version, or if users ask for v9.

## Consequences

No license key is needed to build or contribute. Defects in v8 itself stay. Supporting v9 later would be a separate package or a major change, and needs a key in CI.
