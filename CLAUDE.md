# IntegrationFlow – Claude Code Project Specification

> **Product:** IntegrationFlow  
> **Category:** .NET Distributed Integration Testing  
> **Status:** Released; see section 0 for the current state  
> **Primary language:** C#  
> **Primary framework:** .NET 10 LTS  
> **License:** MIT  
> **Goal:** Build a popular, extensible, open-source .NET testing ecosystem.

---

# 0. Current state (read this first)

Updated 2026-11-29. Sections 1–23 below are the **original specification**. They still describe the vision and the rules to follow, but their code samples are design targets, not the actual API. Where they differ from this section or from an accepted decision record, those win.

## Released

`0.1.0`–`0.5.0` are on NuGet. All packages share one version.

| Package (`Dotnetstore.IntegrationFlow.*`) | Provides | References |
|---|---|---|
| `Core` | Contracts, exceptions, message log abstractions | none |
| `Engine` | Builder, dependency graph, lifecycle, readiness, telemetry | Core |
| `PostgreSql` | PostgreSQL container and data reset | Core |
| `SqlServer` | SQL Server container and data reset | Core |
| `RabbitMQ` | RabbitMQ container, publishing, broker observation | Core |
| `MassTransit` | In-process observation of a MassTransit v8 bus | Core |
| `Wolverine` | In-process observation of Wolverine 6 (not yet released) | Core |
| `Testing` | Event, ordering, eventual and consistency assertions | Core, Engine |
| `Testing.Xunit` | xUnit v3 fixture | Testing |

Samples: `samples/OrderWorkflow` and `samples/MassTransitOrders`. Shared internal source is in `shared/`.

## Where the truth is

- Decisions: `docs/architecture/decisions/`. Plan and reference table: `docs/architecture/implementation-plan.md`.
- Public API: `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` in each project under `src/`.
- Usage: `docs/`. Changes: `CHANGELOG.md`.

## Where the specification no longer applies

- Providers reference Core only, not Engine (ADR 0001).
- There is no `Diagnostics` package and no `WithDiagnostics()`. Subscribe to the names in `IntegrationFlowDiagnostics` (ADR 0014).
- There is no `environment.Events` or `environment.Messaging`. Assertions work on an `IMessageLog` from an observer.
- MassTransit is v8 only, because v9 is commercial (ADRs 0016–0018).
- SQL Server was deferred in the specification and has since been built (ADR 0019).

## Not built

HTTP mocking, Aspire, NUnit, a .NET 11 target, benchmarks and compatibility tests across versions. Do not start one without being asked.

## Working

```sh
dotnet build                      # warnings are errors
dotnet test                       # needs Docker with Linux containers
dotnet test --filter-not-trait "Category=Docker" --ignore-exit-code 8
dotnet format --verify-no-changes
```

- Work on a branch and open a pull request. The maintainer merges.
- Record new public members in `PublicAPI.Unshipped.txt`; the build fails otherwise.
- Releasing: see `CONTRIBUTING.md`. Only the maintainer publishes a release.

---

# 1. Instructions for Claude Code

You are working on **IntegrationFlow**, an open-source .NET framework for testing distributed applications and event-driven architectures.

Your responsibility is to help design, implement, test, document and maintain a production-quality NuGet ecosystem.

Follow these rules throughout the project:

1. Follow Clean Architecture and SOLID principles.
2. Prefer composition over inheritance.
3. Keep the public API simple, consistent and intuitive.
4. Use modern C# and asynchronous programming.
5. Support CancellationToken on all relevant asynchronous operations.
6. Avoid unnecessary abstractions and premature generalization.
7. Do not expose implementation-specific types in public Core APIs.
8. Keep infrastructure providers independent of each other.
9. Never use arbitrary Task.Delay() calls for synchronization.
10. Use deterministic readiness checks, polling and explicit timeouts.
11. Ensure correct asynchronous resource cleanup.
12. Write tests for every significant feature.
13. Prefer small, incremental and verifiable implementation steps.
14. Keep documentation and examples synchronized with implementation.
15. Do not implement speculative features without first establishing their requirements.

Before implementing a major architectural change:
- Inspect the existing solution.
- Understand the current abstractions.
- Check dependency boundaries.
- Explain the proposed change.
- Identify compatibility implications.

Never silently replace existing architectural decisions.

When requirements are unclear, ask before introducing significant complexity.

**Important:** The examples in this specification describe intended API design. They are not necessarily existing implementations. Treat them as design targets and refine them where technical validation indicates a better solution.

---

# 2. Product Vision

## 2.1 What is IntegrationFlow?

IntegrationFlow is a developer-focused integration testing framework for distributed .NET applications.

Its primary purpose is to simplify testing applications involving:

- ASP.NET Core APIs.
- Relational databases.
- Message brokers.
- Event-driven architectures.
- Background workers.
- External HTTP services.
- Distributed application environments.

IntegrationFlow should provide a consistent API for provisioning infrastructure, orchestrating application dependencies, observing messages and verifying complete workflows.

### Product tagline

**IntegrationFlow – Test the entire flow. Not just the individual components.**

### Product positioning

IntegrationFlow should complement existing technologies rather than replace them.

It should build on established projects such as:

- Testcontainers for .NET.
- Respawn.
- RabbitMQ.Client.
- MassTransit.
- WireMock.Net.
- Microsoft.AspNetCore.Mvc.Testing.
- Microsoft.Extensions.Hosting.
- OpenTelemetry.
- .NET Aspire.

IntegrationFlow provides the orchestration and testing experience connecting these technologies.

## 2.2 Main objectives

The framework must:

1. Make distributed integration testing easier.
2. Reduce repetitive test infrastructure code.
3. Provide reliable asynchronous assertions.
4. Make message-driven workflows easy to test.
5. Support real infrastructure rather than relying exclusively on mocks.
6. Offer deterministic test execution.
7. Support parallel test execution and resource isolation.
8. Remain extensible through independent provider packages.
9. Provide excellent developer documentation.
10. Become a recognizable and widely adopted NuGet ecosystem.

## 2.3 Target audience

- .NET backend developers.
- Microservice developers.
- Event-driven architecture developers.
- Teams using RabbitMQ and MassTransit.
- Developers using .NET Aspire.
- Teams building distributed systems.

---

# 3. Technology Stack

Use the following technology choices unless there is a documented reason to change them.

| Technology | Purpose |
|---|---|
| C# | Primary language |
| .NET 10 | Primary target framework |
| .NET 11 | Additional target after compatibility verification |
| Microsoft.Extensions.DependencyInjection | Dependency injection |
| Microsoft.Extensions.Hosting | Hosting abstractions |
| Microsoft.Extensions.Logging | Logging |
| Microsoft.Extensions.Options | Configuration |
| Testcontainers for .NET | Container lifecycle |
| Respawn | Database reset |
| RabbitMQ.Client | RabbitMQ integration |
| MassTransit | Messaging adapter (v8 only; v9 is commercial) |
| WireMock.Net | HTTP mocking |
| OpenTelemetry | Diagnostics |
| xUnit | Initial testing framework |
| NUnit | Future testing adapter |
| GitHub Actions | CI/CD |
| NuGet | Package distribution |

Use Central Package Management through Directory.Packages.props.

Keep third-party dependencies up to date, but verify compatibility before upgrading.

Avoid introducing dependencies into Dotnetstore.IntegrationFlow.Core unless absolutely necessary.

---

# 4. Architecture

Use Clean Architecture with dependency inversion.

The architecture consists of:

1. Public API.
2. Core abstractions.
3. IntegrationFlow Engine.
4. Testing abstractions.
5. Infrastructure providers.
6. Diagnostics.

## 4.1 Core

Project:

Dotnetstore.IntegrationFlow.Core

Responsibilities:

- Public abstractions.
- Resource contracts.
- Environment contracts.
- Configuration models.
- Lifecycle contracts.
- Resource states.
- Exception types.
- Provider registration contracts.

Core must not depend on:

- Testcontainers.
- RabbitMQ.Client.
- MassTransit.
- xUnit.
- NUnit.
- SQL Server providers.
- PostgreSQL providers.

## 4.2 Engine

Project:

Dotnetstore.IntegrationFlow.Engine

Responsibilities:

- Environment orchestration.
- Resource lifecycle.
- Dependency graph.
- Startup coordination.
- Parallel resource startup.
- Readiness coordination.
- Shutdown coordination.
- Resource cleanup.
- Isolation management.
- Failure handling.

Engine depends on Core.

## 4.3 Testing

Project:

Dotnetstore.IntegrationFlow.Testing

Responsibilities:

- Testing abstractions.
- Test environments.
- Event assertions.
- Message assertions.
- Eventual assertions.
- Test scenarios.
- Message observation.
- Test lifecycle support.

## 4.4 Infrastructure providers

Each infrastructure provider must be implemented independently.

Examples:

- PostgreSQL.
- SQL Server.
- RabbitMQ.
- HTTP.
- MassTransit.
- Aspire.

Providers must not create dependencies on unrelated providers.

## 4.5 Diagnostics

> Not created: see ADR 0014.

Project:

Dotnetstore.IntegrationFlow.Diagnostics

Responsibilities:

- Structured logging.
- ActivitySource.
- OpenTelemetry integration.
- Resource startup diagnostics.
- Resource failure diagnostics.
- Test execution diagnostics.
- Timing information.

Diagnostics should be optional.

---

# 5. Repository Structure

Use the following proposed repository layout:

```text
IntegrationFlow/
│
├── src/
│   ├── Dotnetstore.IntegrationFlow.Core/
│   ├── Dotnetstore.IntegrationFlow.Engine/
│   ├── Dotnetstore.IntegrationFlow.Testing/
│   ├── Dotnetstore.IntegrationFlow.Testing.Xunit/
│   ├── Dotnetstore.IntegrationFlow.PostgreSql/
│   ├── Dotnetstore.IntegrationFlow.SqlServer/
│   ├── Dotnetstore.IntegrationFlow.RabbitMQ/
│   ├── Dotnetstore.IntegrationFlow.MassTransit/
│   ├── Dotnetstore.IntegrationFlow.Http/
│   ├── Dotnetstore.IntegrationFlow.Aspire/
│   └── Dotnetstore.IntegrationFlow.Diagnostics/
│
├── tests/
│   ├── Dotnetstore.IntegrationFlow.Core.Tests/
│   ├── Dotnetstore.IntegrationFlow.Engine.Tests/
│   ├── Dotnetstore.IntegrationFlow.Testing.Tests/
│   ├── Dotnetstore.IntegrationFlow.PostgreSql.Tests/
│   ├── Dotnetstore.IntegrationFlow.RabbitMQ.Tests/
│   ├── Dotnetstore.IntegrationFlow.MassTransit.Tests/
│   └── Dotnetstore.IntegrationFlow.EndToEnd.Tests/
│
├── samples/
│   ├── BasicApi/
│   ├── PostgreSqlApi/
│   ├── RabbitMqMessaging/
│   ├── MassTransit/
│   └── DistributedApplication/
│
├── benchmarks/
├── docs/
│   ├── getting-started/
│   ├── concepts/
│   ├── providers/
│   ├── examples/
│   └── architecture/
│
├── .github/
│   ├── workflows/
│   ├── ISSUE_TEMPLATE/
│   └── PULL_REQUEST_TEMPLATE.md
│
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── Dotnetstore.IntegrationFlow.slnx
├── README.md
├── LICENSE
├── CONTRIBUTING.md
├── CODE_OF_CONDUCT.md
└── SECURITY.md
```

Do not create all projects immediately.

Start with the Core, Engine, Testing, xUnit, PostgreSQL and RabbitMQ projects.

Introduce additional projects when their functionality is implemented and tested.

---

# 6. Public API Design

The public API is one of the most important parts of IntegrationFlow.

Prioritize discoverability, consistency and ease of use.

The API should use a fluent builder pattern.

## 6.1 Environment builder

Intended usage:

```csharp
await using var environment =
    await IntegrationEnvironment
        .CreateBuilder()
        .WithPostgreSql()
        .WithRabbitMq()
        .BuildAndStartAsync();
```

Advanced configuration:

```csharp
var builder = IntegrationEnvironment
    .CreateBuilder()
    .WithTimeout(TimeSpan.FromMinutes(2))
    .WithStartupParallelism(4)
    .WithDiagnostics()
    .WithPostgreSql()
    .WithRabbitMq();
```

Support both explicit lifecycle management and convenience methods.

Preferred lifecycle:

```csharp
var environment = await builder.BuildAsync();

await environment.StartAsync();
await environment.WaitUntilReadyAsync();
```

Convenience lifecycle:

```csharp
var environment = await builder.BuildAndStartAsync();
```

Define and document precise ownership and cleanup semantics.

## 6.2 Environment abstraction

Intended interface:

```csharp
public interface IIntegrationEnvironment
    : IAsyncDisposable
{
    EnvironmentState State { get; }

    IReadOnlyCollection<IResourceHandle>
        Resources { get; }

    Task StartAsync(
        CancellationToken cancellationToken = default);

    Task StopAsync(
        CancellationToken cancellationToken = default);

    Task WaitUntilReadyAsync(
        CancellationToken cancellationToken = default);

    T GetResource<T>()
        where T : IResourceHandle;
}
```

The implementation must define:

- Valid state transitions.
- Startup failure handling.
- Partial startup cleanup.
- Concurrent lifecycle operation handling.
- Idempotent shutdown behavior.
- Cancellation semantics.

Suggested states:

```text
Created
Starting
Running
Stopping
Stopped
Failed
```

## 6.3 Resource abstractions

Separate internal lifecycle management from public resource access.

Public handle:

```csharp
public interface IResourceHandle
{
    string Name { get; }

    ResourceState State { get; }
}
```

Internal/provider lifecycle abstraction:

```csharp
public interface IIntegrationResource
{
    string Name { get; }

    ResourceState State { get; }

    IReadOnlyCollection<string> Dependencies { get; }

    Task StartAsync(
        CancellationToken cancellationToken = default);

    Task StopAsync(
        CancellationToken cancellationToken = default);

    Task WaitUntilReadyAsync(
        CancellationToken cancellationToken = default);
}
```

Consider making provider implementation contracts internal where possible.

Do not expose implementation-specific container types in Core.

## 6.4 Resource providers

Intended abstraction:

```csharp
public interface IResourceProvider
{
    string ResourceType { get; }

    IIntegrationResource Create(
        ResourceConfiguration configuration);
}
```

Providers should be registered through a central builder or provider registration mechanism.

Provider registration must support future third-party extensions.

---

# 7. Resource Lifecycle and Orchestration

The engine must coordinate resources according to their dependencies.

Example:

```text
API
 |
 +---- PostgreSQL
 |
 +---- RabbitMQ
         |
         +---- Event Consumer
```

Resources without dependencies may start in parallel.

Resources with dependencies must wait until their prerequisites are ready.

Implement:

- Dependency graph.
- Cycle detection.
- Topological ordering.
- Parallel startup.
- Configurable startup concurrency.
- Readiness checks.
- Startup timeout.
- Graceful shutdown.
- Reverse dependency shutdown ordering.
- Partial startup cleanup.

## 7.1 Readiness checks

Intended abstraction:

```csharp
public interface IResourceReadinessCheck
{
    Task<ReadinessResult> CheckAsync(
        CancellationToken cancellationToken = default);
}
```

Readiness must be based on actual service availability.

Never assume that a running container means its service is ready.

Use configurable retry intervals, timeout and diagnostic information.

## 7.2 Lifecycle requirements

The implementation must:

- Support CancellationToken.
- Prevent conflicting concurrent lifecycle operations.
- Handle startup failures.
- Clean up partially started resources.
- Avoid resource leaks.
- Provide actionable exceptions.
- Support asynchronous disposal.

---

# 8. PostgreSQL Provider

Package:

Dotnetstore.IntegrationFlow.PostgreSql

Dependency:

Testcontainers PostgreSQL module.

Optional database reset integration:

Respawn.

Intended configuration:

```csharp
.WithPostgreSql(options =>
{
    options.Database = "integration";
    options.Username = "postgres";
    options.Password = "postgres";
})
```

Intended usage:

```csharp
var postgres =
    environment.GetResource<PostgreSqlResource>();

var connectionString =
    postgres.ConnectionString;
```

Database reset:

```csharp
await postgres.ResetAsync();
```

Optional reset configuration:

```csharp
await postgres.ResetAsync(options =>
{
    options.ExcludedTables.Add("MigrationHistory");
});
```

Requirements:

- Container lifecycle.
- Readiness checks.
- Connection string access.
- Database reset.
- Schema support.
- Configurable database credentials.
- Configurable image/version.
- Diagnostics.
- Cleanup.

Do not assume all PostgreSQL users need the same reset strategy.

Document transaction, migration and schema considerations.

---

# 9. RabbitMQ Provider

Package:

Dotnetstore.IntegrationFlow.RabbitMQ

Dependency:

RabbitMQ.Client and Testcontainers RabbitMQ module.

RabbitMQ is one of the most important components of IntegrationFlow.

The objective is to make distributed messaging tests significantly easier.

## 9.1 Configuration

Intended usage:

```csharp
.WithRabbitMq(options =>
{
    options.VirtualHost = "/";
    options.CreateManagementPlugin = false;
})
```

## 9.2 Resource access

```csharp
var rabbit =
    environment.GetResource<RabbitMqResource>();
```

## 9.3 Message publishing

```csharp
await rabbit.Messages.PublishAsync(
    new OrderCreated(orderId));
```

## 9.4 Message observation

Intended usage:

```csharp
var message =
    await rabbit.Messages.WaitForAsync<OrderCreated>();
```

## 9.5 Event assertions

```csharp
await rabbit.Messages
    .ShouldReceive<OrderCreated>()
    .WithTimeout(TimeSpan.FromSeconds(10))
    .Where(x => x.OrderId == orderId)
    .VerifyAsync();
```

Support:

- Message publishing.
- Message observation.
- Queue and exchange management.
- Routing keys.
- Correlation IDs.
- Causation IDs.
- Message headers.
- Event assertions.
- Timeout diagnostics.
- Consumer assertions.
- Duplicate detection.
- Dead-letter testing.
- Retry testing.

## 9.6 Important messaging design constraints

Distinguish between:

- Message published.
- Message routed.
- Message delivered.
- Message consumed.
- Message successfully processed.

These are not equivalent events.

Do not claim that a message has been consumed merely because it was published.

Observation must not accidentally consume or remove messages from application queues.

Prefer dedicated observer queues and bindings, or appropriate transport-level observers.

Clearly document delivery guarantees and possible limitations.

---

# 10. MassTransit Integration

Package:

Dotnetstore.IntegrationFlow.MassTransit

MassTransit must be an optional adapter.

Do not require MassTransit for users who use RabbitMQ.Client directly.

Intended API:

```csharp
await environment.Messaging
    .ShouldPublish<OrderCreated>()
    .Where(x => x.OrderId == orderId)
    .VerifyAsync();
```

Consumer assertion:

```csharp
await environment.Messaging
    .ShouldConsume<OrderCreated>()
    .Within(TimeSpan.FromSeconds(10))
    .VerifyAsync();
```

Support:

- Publish observation.
- Consumer observation.
- Correlation.
- Retry testing.
- Outbox testing.
- Failure diagnostics.
- Message headers.
- Integration with RabbitMQ.

Reuse MassTransit's supported observation and testing mechanisms where appropriate.

Avoid duplicating MassTransit functionality unnecessarily.

---

# 11. Event Assertions

Event assertions are a core differentiator.

The framework must support eventual consistency without arbitrary delays.

Intended API:

```csharp
await environment.Events
    .ShouldContain<OrderCreated>()
    .Where(x => x.OrderId == orderId)
    .Within(TimeSpan.FromSeconds(10))
    .VerifyAsync();
```

Required assertion capabilities:

| Assertion | Description |
|---|---|
| ShouldContain | Wait for an event |
| ShouldNotContain | Verify absence within a defined window |
| Exactly | Verify exact count |
| AtLeast | Verify minimum count |
| Where | Filter by payload |
| Within | Configure timeout |
| InOrder | Verify event ordering |
| WithCorrelationId | Filter by correlation |
| VerifyAsync | Execute assertion |

Consider a common internal assertion engine.

Keep provider-specific observation separate from assertion logic.

Assertions must produce useful failure messages.

Example:

```text
Expected OrderCreated within 10 seconds.

Observed:
- OrderAccepted
- InventoryReserved

Missing:
- OrderCreated

CorrelationId: 12345
Environment: IntegrationTest-01
```

The exact implementation and message collection semantics must be designed and tested.

---

# 12. Testing API and xUnit

Package:

Dotnetstore.IntegrationFlow.Testing.Xunit

Start with xUnit integration.

Do not couple Core or Engine to xUnit.

Support:

- Fixtures.
- Shared environments.
- Per-test environments.
- Per-test-class environments.
- Cleanup.
- Parallel test execution.
- Test collection isolation.

Consider the following usage:

```csharp
public class OrderTests
{
    private readonly IIntegrationEnvironment _environment;

    public OrderTests(
        IIntegrationEnvironment environment)
    {
        _environment = environment;
    }
}
```

This is an illustrative constructor pattern.

Determine the appropriate xUnit fixture and dependency injection strategy based on the supported xUnit version.

Avoid creating a custom test runner.

Keep the framework compatible with normal xUnit execution.

---

# 13. Diagnostics

Package:

Dotnetstore.IntegrationFlow.Diagnostics

Use:

- Microsoft.Extensions.Logging.
- System.Diagnostics.ActivitySource.
- System.Diagnostics.Metrics.
- OpenTelemetry integration.

Track:

- Environment startup.
- Resource startup.
- Readiness duration.
- Resource failures.
- Message observation.
- Assertion execution.
- Timeout occurrences.
- Cleanup operations.

Diagnostics must be useful even when OpenTelemetry is not installed.

Do not log credentials, secrets or sensitive message payloads by default.

---

# 14. .NET Aspire Integration

Package:

Dotnetstore.IntegrationFlow.Aspire

Aspire is optional.

IntegrationFlow should complement Aspire rather than replace it.

Aspire should own resources that it provisions.

IntegrationFlow should connect to existing Aspire resources and provide testing and assertion capabilities.

Avoid duplicate resource lifecycle ownership.

Potential capabilities:

- Connect to Aspire-managed services.
- Resolve service endpoints.
- Integrate with distributed application testing.
- Add message assertions.
- Add diagnostics.
- Support end-to-end testing.

Use official Aspire APIs rather than creating a parallel orchestration engine for the same resources.

---

# 15. Package Structure and Dependency Rules

Official NuGet packages:

```text
Dotnetstore.IntegrationFlow.Core
Dotnetstore.IntegrationFlow.Engine
Dotnetstore.IntegrationFlow.Testing
Dotnetstore.IntegrationFlow.Testing.Xunit
Dotnetstore.IntegrationFlow.PostgreSql
Dotnetstore.IntegrationFlow.SqlServer
Dotnetstore.IntegrationFlow.RabbitMQ
Dotnetstore.IntegrationFlow.MassTransit
Dotnetstore.IntegrationFlow.Http
Dotnetstore.IntegrationFlow.Aspire
Dotnetstore.IntegrationFlow.Diagnostics
```

All official packages should initially follow the same version number.

Example:

```text
Dotnetstore.IntegrationFlow.Core          1.0.0
Dotnetstore.IntegrationFlow.Engine        1.0.0
Dotnetstore.IntegrationFlow.Testing       1.0.0
Dotnetstore.IntegrationFlow.PostgreSql    1.0.0
Dotnetstore.IntegrationFlow.RabbitMQ      1.0.0
```

Dependency rules:

1. Core must not depend on infrastructure providers.
2. Engine depends on Core.
3. Testing depends on Engine and Core.
4. xUnit adapter depends on Testing.
5. PostgreSQL provider depends on Core only (ADR 0001).
6. RabbitMQ provider depends on Core only (ADR 0001).
7. MassTransit adapter depends on the messaging abstractions in Core only.
8. HTTP provider must not depend on database providers.
9. Aspire adapter must not be required for ordinary environments.
10. Diagnostics must remain optional.

Use architecture tests to enforce dependency boundaries.

---

# 16. Testing Strategy

IntegrationFlow itself must be extensively tested.

Use four testing levels.

## Level 1: Unit tests

Test:

- State transitions.
- Dependency graph.
- Cycle detection.
- Builder configuration.
- Timeout behavior.
- Cancellation.
- Error handling.
- Lifecycle coordination.

These tests must run without Docker.

Use fake resource implementations.

## Level 2: Provider integration tests

Use real containers.

Test:

- PostgreSQL startup.
- RabbitMQ startup.
- Readiness.
- Connection strings.
- Database reset.
- Message publishing.
- Message observation.
- Cleanup.

## Level 3: End-to-end tests

Create a real ASP.NET Core application.

Test complete flows:

HTTP request → Database → Message broker → Consumer → Database.

Verify that the entire workflow behaves correctly.

## Level 4: Compatibility tests

Test:

- Supported .NET versions.
- Supported xUnit versions.
- RabbitMQ versions.
- MassTransit compatibility.
- Container image compatibility.
- Package dependency compatibility.

## Quality requirements

- No arbitrary Task.Delay synchronization.
- CancellationToken support.
- Correct async disposal.
- No resource leaks.
- Parallel execution support.
- Actionable exception messages.
- Deterministic readiness checks.
- No unnecessary global mutable state.
- Public API compatibility checks.

---

# 17. MVP Scope

The first public release should be intentionally limited.

## Included in MVP

- Core abstractions.
- Environment builder.
- Resource registry.
- Resource lifecycle.
- Dependency graph.
- Parallel startup.
- Readiness checks.
- PostgreSQL provider.
- RabbitMQ provider.
- Message observation.
- Event assertions.
- xUnit adapter.
- Database reset.
- Basic diagnostics.
- Complete documentation.

## Deferred until after MVP

- SQL Server.
- Aspire.
- Advanced failure simulation.
- Kafka.
- NUnit.
- Advanced distributed tracing.
- Complex event replay.
- Advanced performance testing.

MassTransit support should be developed as an early extension, but must not block a working Core and RabbitMQ release.

## MVP acceptance scenario

The first release is not complete until this scenario works:

1. Start PostgreSQL.
2. Start RabbitMQ.
3. Start an ASP.NET Core application.
4. Send an HTTP request creating an order.
5. Persist the order in PostgreSQL.
6. Publish OrderCreated.
7. Observe the event.
8. Process the event in a consumer.
9. Verify the resulting database state.
10. Clean up all resources.

The entire scenario must run automatically and reliably.

---

# 18. Implementation Roadmap

> Sprints 1–8 are done, with the differences listed in section 0.

Implement the project incrementally.

## Sprint 1 – Foundation

- Create solution.
- Configure SDK and package management.
- Create Core.
- Define resource abstractions.
- Define environment states.
- Define exceptions.
- Add unit tests.

## Sprint 2 – Engine

- Environment builder.
- Resource registry.
- Dependency graph.
- Lifecycle orchestration.
- Parallel startup.
- Readiness.
- Cleanup.

## Sprint 3 – PostgreSQL

- Testcontainers integration.
- Connection string handling.
- Respawn integration.
- PostgreSQL integration tests.

## Sprint 4 – RabbitMQ

- Container provider.
- RabbitMQ lifecycle.
- Message publishing.
- Message observation.
- Correlation tracking.

## Sprint 5 – Testing API

- Event assertions.
- Eventual assertions.
- Timeouts.
- xUnit adapter.
- Message assertions.

## Sprint 6 – MassTransit

- Adapter architecture.
- Publish observation.
- Consumer observation.
- Retry tests.
- Outbox tests.

## Sprint 7 – Diagnostics and stability

- Logging.
- ActivitySource.
- OpenTelemetry.
- Cleanup.
- Parallel execution.
- Failure handling.

## Sprint 8 – Release

- Documentation.
- Samples.
- CI/CD.
- NuGet packages.
- GitHub release.
- Community onboarding.

Estimated development time: approximately 9–12 weeks for a focused first implementation.

---

# 19. GitHub and Open Source Strategy

Use MIT license unless a licensing review suggests otherwise.

Repository must include:

- README.md.
- CONTRIBUTING.md.
- CODE_OF_CONDUCT.md.
- SECURITY.md.
- License.
- Issue templates.
- Pull request templates.
- GitHub Discussions.
- GitHub Actions.
- NuGet publishing workflow.
- Automated dependency updates.
- API compatibility checks.

## README requirements

The README must immediately communicate:

1. What IntegrationFlow is.
2. Which problems it solves.
3. A working five-minute getting-started example.
4. Supported providers.
5. Installation instructions.
6. Complete sample tests.
7. Documentation links.
8. Contribution instructions.

Prioritize practical examples over lengthy architectural descriptions.

Create sample projects demonstrating:

- ASP.NET Core + PostgreSQL.
- RabbitMQ messaging.
- MassTransit.
- Complete order workflow.
- Aspire integration.

---

# 20. Future Roadmap

After the first stable release, consider:

## Infrastructure providers

- SQL Server.
- MongoDB.
- Redis.
- Kafka.
- Azure Service Bus.
- PostgreSQL extensions.
- Elasticsearch.

## Testing capabilities

- Failure simulation.
- Network interruption.
- Message duplication.
- Event replay.
- Dead-letter assertions.
- Retry verification.
- Transactional outbox testing.
- Idempotency testing.
- Distributed workflow verification.

## Developer experience

- NUnit adapter.
- MSTest adapter.
- Better diagnostics.
- Test execution reports.
- Resource visualization.
- CI/CD integrations.
- Performance benchmarks.

Do not implement these until the core product has proven its value.

---

# 21. Definition of Done

A feature is complete only when:

- Implementation is complete.
- Public API is reviewed.
- Unit tests pass.
- Relevant integration tests pass.
- Cancellation is handled.
- Cleanup is verified.
- Error handling is tested.
- Documentation is updated.
- Sample usage is available.
- Package dependencies are reviewed.
- Build succeeds.

A release candidate must build and pass the full supported test suite.

---

# 22. Claude Code Implementation Workflow

Use the following workflow when implementing IntegrationFlow.

## Phase A – Repository inspection

First inspect the repository and determine whether an existing solution exists.

Do not overwrite existing files.

Identify:
- Existing projects.
- SDK versions.
- Package versions.
- Existing conventions.
- Existing tests.
- Existing architecture.

## Phase B – Architecture validation

Before implementing features, review the proposed architecture.

Identify:
- Missing abstractions.
- Circular dependency risks.
- Unnecessary abstractions.
- Lifecycle risks.
- Messaging observation challenges.
- Public API usability problems.

Produce a short architecture decision report.

Document significant decisions using ADRs under:

```text
docs/architecture/decisions/
```

## Phase C – Foundation implementation

Implement only:

1. Solution structure.
2. Core.
3. Resource abstractions.
4. Environment state machine.
5. Engine.
6. Dependency graph.
7. Unit tests.

Do not start implementing all infrastructure providers at once.

## Phase D – Incremental development

For every implementation phase:

1. Explain the goal.
2. Identify files to create or modify.
3. Implement a coherent feature.
4. Build the solution.
5. Run relevant tests.
6. Fix failures.
7. Update documentation.
8. Summarize changes.
9. Identify the next step.

Do not proceed to unrelated functionality while the current phase has failing tests.

## Phase E – Release preparation

Verify:

- All packages build.
- Package dependencies are correct.
- Public APIs are documented.
- Samples compile.
- Integration tests pass.
- CI pipeline succeeds.
- NuGet metadata is correct.

Never publish a NuGet package without explicit authorization.

---

# 23. First Task for Claude Code

Done: the plan was approved and implemented. Start from section 0.

**The primary objective is not to build the largest possible testing framework. It is to build the most pleasant and reliable developer experience for testing distributed .NET applications.**
