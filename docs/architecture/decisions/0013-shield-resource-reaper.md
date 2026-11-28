# 0013. The resource reaper is started without the caller's token

**Status:** Accepted (2026-11-28)

## Context

In Testcontainers 4.17.0, cancelling a start between the creation and the start of the process-wide reaper container makes every later container start in that process fail with a name conflict. One timed-out environment would break all tests after it.

## Decision

Container providers start the reaper first, with no cancellation, and only abandon the wait if the caller cancels. The code is one file in shared/, compiled into each provider.

## Consequences

Verified by cancelling the first start in fresh processes: 3 of 13 were broken before the change and 0 of 21 after. There is no automated regression test, because it needs a new process and exact timing. Recheck when Testcontainers is upgraded.
