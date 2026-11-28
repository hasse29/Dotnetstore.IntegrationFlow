# 0010. Packages and namespaces use the Dotnetstore prefix

**Status:** Accepted (2026-11-28)

## Context

The specification names packages IntegrationFlow.*, which does not match the solution and repository.

## Decision

Use Dotnetstore.IntegrationFlow.* for packages and projects, and Dotnetstore.IntegrationFlow as the root namespace.

## Consequences

Package names in CLAUDE.md are read with this prefix. Type names such as IntegrationEnvironment are unchanged.
