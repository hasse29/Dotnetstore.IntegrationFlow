# 0015. Versioning and release

**Status:** Accepted (2026-11-28)

## Context

All packages share one version. Nothing has been published, and the API has no users yet.

## Decision

MinVer derives the version from tags prefixed v; the first release is 0.1.0. PublicApiAnalyzers tracks the public API. Publishing happens only from a published GitHub release, with NuGet trusted publishing.

## Consequences

Below 1.0 the API may change between minor versions. Releasing requires one-time setup on nuget.org and GitHub, described in CONTRIBUTING.md. RS0026 is disabled because the affected overloads differ in a required parameter.
