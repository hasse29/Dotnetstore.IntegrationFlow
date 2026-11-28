# 0004. The engine owns readiness polling

**Status:** Accepted (2026-11-28)

## Context

The specification has both a per-resource wait method and a separate readiness check, so every provider would reimplement polling.

## Decision

A resource implements a single probe, CheckReadinessAsync, and supplies ReadinessOptions. The engine polls and enforces the timeout.

## Consequences

Retry and timeout behavior is the same for all providers and testable with a fake TimeProvider.
