# 0020. Reset defaults, more databases and consistency assertions

**Status:** Accepted (2026-11-29)

## Context

Using 0.4.0 on an application showed three gaps. A default reset deleted Entity Framework's migration history, so the next migration failed. Tests with a database per test had to rewrite connection strings and could not reset those databases. Checking that something does not happen still needed a fixed delay.

## Decision

- `ExcludedTables` contains `__EFMigrationsHistory` from the start, for both database providers. This replaces the earlier behavior of excluding nothing. It is a visible list entry rather than a flag, so it can be removed. Other tools' tables are not guessed.
- `CreateDatabaseAsync` returns a database with a connection string and reset. There is no drop: the server is disposable.
- `Consistently` mirrors `Eventually`. A check that throws fails the assertion, because an unknown state is not an unchanged one.

## Consequences

A test that relied on the history being deleted has to say so. Many databases use memory until the server stops.
