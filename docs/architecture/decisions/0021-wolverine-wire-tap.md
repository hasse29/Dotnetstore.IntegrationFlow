# 0021. Observe Wolverine through its wire tap

**Status:** Accepted (2026-11-29)

## Context

An application using Wolverine could only be tested by the effects of its messages. Wolverine offers `IWireTap` for recording messages, enabled per endpoint, and applies `IWolverineExtension` services at startup. Its tracking sessions cover one action at a time rather than a whole test.

## Decision

- A separate package, `Wolverine`, referencing Core only, for Wolverine `[6.65.1, 7.0.0)`.
- Register a keyed wire tap and an extension that enables it on all listeners, senders and local queues, so the application needs no change.
- Wolverine reports success both for a send and for a handled message. They are told apart by `Envelope.Attempts`, which is zero for a send. This was measured, not documented by Wolverine, and is covered by tests.
- Log names follow Wolverine: `Sent`, `Handled`, `Failed`.
- Bodies are not recorded: reading them could serialize a message that never left the process.

## Consequences

A change in how Wolverine fills `Attempts` would break the separation; the tests would show it. An application's own wire tap is replaced during tests.
