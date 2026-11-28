# 0019. SQL Server provider

**Status:** Accepted (2026-11-28)

## Context

SQL Server was deferred until after the MVP. Its container requires accepting Microsoft's license, which the Testcontainers module does on the caller's behalf. The newest `Microsoft.Data.SqlClient` is a major version ahead of the one EF Core 10 uses.

## Decision

- The provider mirrors the PostgreSQL provider: its own package referencing Core only, with a Testcontainers module and Respawn.
- Registration fails unless `SqlServerOptions.AcceptEula` is set, so that a library does not accept a license silently.
- No `Username` option: the module's administrator is `sa`.
- Reference `Microsoft.Data.SqlClient` 6.1, so that EF Core applications are not forced to a new major version. Pin `System.Security.Cryptography.Pkcs` to a version without known vulnerabilities.
- Reset leaves the history tables of temporal tables alone, because rows cannot be deleted from them.

## Consequences

Using the provider takes one more line than the others. The SqlClient major version has to be raised deliberately. The image runs on x64 only, and the tests on Linux take longer and download more.
