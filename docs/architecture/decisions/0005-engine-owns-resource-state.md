# 0005. The engine owns resource state

**Status:** Accepted (2026-11-28)

## Context

Self-reported state would require a correct state machine in every provider.

## Decision

The engine is the only writer. A resource returns ResourceContext.State from its State property.

## Consequences

ResourceContext is abstract and implemented by the engine. The engine never relies on the value a resource reports.
