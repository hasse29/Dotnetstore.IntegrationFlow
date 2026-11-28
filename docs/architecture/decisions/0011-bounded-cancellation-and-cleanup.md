# 0011. Cancellation and cleanup are bounded

**Status:** Accepted (2026-11-28)

## Context

A resource that ignores its cancellation token could otherwise hang a test run forever.

## Decision

After startup is aborted, the engine waits up to the shutdown timeout for in-flight starts, then cleans up anyway. The shutdown timeout also applies to each resource stop separately.

## Consequences

An abandoned start that creates something after cleanup can leak it. Container providers rely on the Testcontainers resource reaper as the backstop. Total shutdown time can reach the timeout multiplied by the depth of the dependency graph.
