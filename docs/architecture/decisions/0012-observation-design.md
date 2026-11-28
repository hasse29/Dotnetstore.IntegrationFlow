# 0012. Observer queues and message contracts

**Status:** Accepted (2026-11-28)

## Context

Assertions must not depend on a transport, observation must not take messages from applications, and a gap in observation must not look like the absence of messages.

## Decision

Core holds ObservedMessage and IMessageLog. A RabbitMQ observer uses one exclusive, server-named queue with all its bindings and an append-only log. Automatic connection recovery is disabled.

## Consequences

A lost connection fails the reader instead of silently resuming with missed messages; it is not retried. Ordering holds within one observer. An observer makes messages routable, which can hide a missing application binding.
