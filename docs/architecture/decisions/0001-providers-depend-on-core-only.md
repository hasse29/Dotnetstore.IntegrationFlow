# 0001. Providers depend on Core only

**Status:** Accepted (2026-11-28)

## Context

The specification (section 15) has providers depend on Core and Engine. Providers only need contracts.

## Decision

Provider projects reference Core. The builder interface is in Core and its implementation in Engine.

## Consequences

Third-party providers are not coupled to orchestration internals. Anything a provider needs from the engine must be exposed as a Core contract.
