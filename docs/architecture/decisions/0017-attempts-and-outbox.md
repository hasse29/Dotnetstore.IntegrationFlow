# 0017. Observing attempts and outbox deliveries

**Status:** Accepted (2026-11-28). Replaces the "no retry counts" part of [ADR 0016](0016-masstransit-v8-and-observers.md).

## Context

MassTransit's observers report neither attempts nor, for the Entity Framework outbox, a message: delivery is a send of stored bytes. A filter added per endpoint ran inside only some retry configurations. With delayed redelivery, the receive observer also reports MassTransit's redelivery filter as a consumer that succeeded.

## Decision

Attach a filter to each consumer message through a consumer configuration observer, which places it inside the retry filters. Record every run. Keep the redelivery filter's reports out of the consumed log. Record outbox sends in their own log, reading the message from the envelope and resolving its type from the message URN.

## Consequences

The adapter now adds a filter to the application's consumers, which records and rethrows. Endpoints configured by hand are not covered. Generic types and custom URNs from the outbox are reported with an error.
