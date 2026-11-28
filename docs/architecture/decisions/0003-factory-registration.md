# 0003. Resources are registered with a factory delegate

**Status:** Accepted (2026-11-28)

## Context

A provider interface with a string ResourceType adds stringly typed indirection.

## Decision

Register with AddResource(name, factory). Providers ship With...() extension methods.

## Consequences

There is no IResourceProvider or ResourceConfiguration type.
