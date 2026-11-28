# 0006. Message observation starts before the action under test

**Status:** Accepted (2026-11-28)

## Context

A queue bound after a message is published never receives it.

## Decision

Observation is opened explicitly and is bound before the action under test. Assertions run against what the observer recorded.

## Consequences

The after-the-fact examples in sections 9.4 and 9.5 of the specification are not implemented.
