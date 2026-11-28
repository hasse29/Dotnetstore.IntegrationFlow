# 0009. xUnit integration is a fixture base class

**Status:** Accepted (2026-11-28)

## Context

xUnit injects fixture types into test constructors, not arbitrary services.

## Decision

Provide IntegrationEnvironmentFixture, which exposes the environment. No custom runner.

## Consequences

Test classes take the fixture, not IIntegrationEnvironment. Implemented in milestone M5.
