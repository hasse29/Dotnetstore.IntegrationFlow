# 0016. MassTransit v8, observed in process

**Status:** Accepted (2026-11-28)

## Context

MassTransit v9 is commercial and needs a license for development, testing and CI. v8 is Apache-2.0, with support ending on 2026-12-31. The specification sketches `environment.Messaging.ShouldConsume<T>()`.

## Decision

Support v8 only, with the dependency range `[8.5.12, 9.0.0)`. Observe through MassTransit's publish and receive observers, registered in the application under test, and expose message logs. `ObservedMessage` gains `ConsumerName` and `Failure`. The environment gets no messaging member: it does not know the application's bus.

Offer no retry counts. In a trial, a filter added from outside ran once per attempt only when the application configured retry for the whole bus, not for one consumer.

## Consequences

Anyone can build and contribute without a license key. v8 receives no fixes after 2026, and applications on v9 cannot use the adapter. A bus in another process is not observed. The message log is compiled into both messaging adapters from `shared/`.
