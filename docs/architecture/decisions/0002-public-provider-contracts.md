# 0002. Provider lifecycle contracts are public

**Status:** Accepted (2026-11-28)

## Context

The specification suggests internal lifecycle contracts. Separate and third-party assemblies cannot implement internal interfaces.

## Decision

Contracts are public, in the namespace Dotnetstore.IntegrationFlow.Providers.

## Consequences

They are part of the compatibility surface. The namespace separates them from what test authors use.
