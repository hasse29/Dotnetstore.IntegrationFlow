# IntegrationFlow implementation plan

**Status:** Approved 2026-11-28. M0–M6 and the MassTransit adapter are implemented. Decisions are recorded in [decisions/](decisions/).
**Date:** 2026-11-28

## 0. Repository inspection (before M0)

| Item | Found |
|---|---|
| Solution | `Dotnetstore.IntegrationFlow.slnx`, empty |
| Other files | `CLAUDE.md`, `.gitignore`, `.idea/` |
| Git | Not a repository |
| SDKs | 10.0.303, 11.0.100 |
| Docker | Server 29.9.3 |
| Existing code, tests, conventions | None |

## 1. Architecture review

The overall shape (Core, Engine, independent providers) is sound. These points need to change or be settled first.

### Proposed deviations from the specification

| # | Spec | Problem | Proposal |
|---|---|---|---|
| D1 | §15: providers depend on Core and Engine | Providers only need contracts. An Engine reference couples third-party providers to orchestration internals. | Providers depend on **Core only**. Builder interface lives in Core, its implementation in Engine. |
| D2 | §6.3: consider internal lifecycle contracts | Separate provider assemblies, including third-party ones, cannot implement internal interfaces. | Lifecycle contracts are public, in `Dotnetstore.IntegrationFlow.Providers`. |
| D3 | §6.4: `IResourceProvider` with string `ResourceType` | Stringly typed, and adds nothing over a factory delegate. | `builder.AddResource(name, factory)`. Providers ship `With…()` extension methods. |
| D4 | §6.3 and §7.1: resources implement `WaitUntilReadyAsync` and there is a separate readiness check | Every provider would reimplement polling and timeouts. | A resource implements one readiness **probe**. The Engine owns polling, interval and timeout. |
| D5 | Resources report their own `State` | Every provider would need a correct state machine. | The Engine is the only writer. Resources read state from the context they are created with. |
| D6 | §9.4, §9.5: wait for a message after the fact | A queue bound after publishing never sees the message. The tests would be flaky or always time out. | Observation is opened **before** the action under test (§9 below). |
| D7 | §9.5 and §11 use `ShouldReceive`/`WithTimeout` and `ShouldContain`/`Within` | Two vocabularies for one operation. | `ShouldContain` and `Within` everywhere. |
| D8 | §13: diagnostics live in an optional package | The Engine cannot emit telemetry through a package it does not reference. | `ILogger`, `ActivitySource` and `Meter` are emitted by the Engine. No separate diagnostics package: see [ADR 0014](decisions/0014-no-diagnostics-package.md). |
| D9 | §12: inject `IIntegrationEnvironment` into test constructors | xUnit injects fixture types, not arbitrary services. | A fixture base class that exposes `Environment`. |

### Risks and constraints

- **MassTransit licensing.** v9 is commercial. v8 stays Apache-2.0, and its [announced maintenance window](https://masstransit.io/introduction/v9-announcement) runs through the end of 2026, about a month from now. Decide before Sprint 6; it does not block the MVP.
- **Consumption cannot be observed from the broker.** With plain RabbitMQ.Client, the MVP can assert that a message was published and observed, not that a consumer processed it. Processing is verified through its effects, such as database state.
- **Observers affect routability.** An observer queue makes a message routable even when the application's own binding is missing. A successful `mandatory` publish or an observation does not prove the application queue received it.
- **Default-exchange publishes** (straight to a queue) cannot be observed with a binding. Document this as unsupported in the MVP.
- **Exchange ownership.** Binding an observer needs the exchange to exist. Either the application has started and declared it, or the test declares it with identical arguments.
- **Shared environments and parallel tests.** `ResetAsync` on a shared database destroys other tests' data, and observers see other tests' messages. MVP rule: tests sharing a database run in one collection; message assertions filter by correlation ID. Per-test databases and virtual hosts come later.
- **Application hosting.** The acceptance scenario needs an ASP.NET Core app. Use `WebApplicationFactory` directly in the MVP, passing in connection strings. Add an adapter package only if the sample shows real repetition.

## 2. Project structure

Project, package and namespace names carry the `Dotnetstore.` prefix ([ADR 0010](decisions/0010-package-prefix.md)). Shorter names below omit it.

```text
src/      IntegrationFlow.Core, .Engine, .Testing, .Testing.Xunit, .PostgreSql, .RabbitMQ
tests/    IntegrationFlow.Core.Tests, .Engine.Tests, .Testing.Tests, .Testing.Xunit.Tests,
          .PostgreSql.Tests, .RabbitMQ.Tests, .Architecture.Tests, .EndToEnd.Tests
samples/  OrderWorkflow (added in Sprint 5; also the end-to-end test subject)
docs/     architecture/decisions/, getting-started/, concepts/, providers/
```

Projects are created in the sprint that needs them. The first step creates only Core, Engine, Core.Tests, Engine.Tests and Architecture.Tests. The existing `.slnx` is kept.

Deferred: SqlServer, MassTransit, Http, Aspire, Diagnostics, benchmarks.

## 3. Project references

| Project | Project references | Package references |
|---|---|---|
| Core | none | Logging.Abstractions |
| Engine | Core | Logging.Abstractions |
| Testing | Core, Engine | none |
| Testing.Xunit | Testing | xunit.v3.extensibility.core |
| PostgreSql | Core | Testcontainers.PostgreSql, Npgsql, Respawn |
| SqlServer | Core | Testcontainers.MsSql, Microsoft.Data.SqlClient, Respawn |
| MassTransit | Core | MassTransit (v8) |
| Wolverine | Core | WolverineFx (6) |
| RabbitMQ | Core | Testcontainers.RabbitMq, RabbitMQ.Client |

Each test project references the project it tests. EndToEnd references the sample, both providers and Testing.Xunit. Architecture tests enforce this table.

## 4. Initial package versions

Latest stable versions on nuget.org on 2026-11-28, except where noted. Not yet restored or compiled together.

| Package | Version | Note |
|---|---|---|
| Microsoft.Extensions.Logging.Abstractions | 10.0.15 | 10.x line for `net10.0` |
| Testcontainers.PostgreSql, Testcontainers.RabbitMq | 4.17.0 | |
| Npgsql | 10.0.4 | 11.0.0 would pull in the 11.x extensions |
| Respawn | 7.0.0 | |
| RabbitMQ.Client | 7.3.0 | |
| xunit.v3, xunit.v3.extensibility.core | 4.0.3 | Uses Microsoft Testing Platform v2 |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.15 | |
| Microsoft.Extensions.TimeProvider.Testing | 10.11.1 | |
| Microsoft.CodeAnalysis.PublicApiAnalyzers | 5.6.0 | Public API compatibility |
| MinVer | 8.0.0 | Version from Git tags; needs Git |

- Central Package Management with transitive pinning.
- `global.json`: SDK `11.0.101`, `rollForward: latestFeature`, and `"test": { "runner": "Microsoft.Testing.Platform" }`.
- Target `net10.0` and `net11.0`, set once in `Directory.Build.props`. Package versions stay on the 10.x lines so that `net10.0` consumers are not pushed to 11.x packages.
- Assertions in our own tests use xUnit `Assert`. No assertion or mocking library; fakes are hand-written.

## 5. Core interfaces and enums

```csharp
namespace Dotnetstore.IntegrationFlow;

public enum EnvironmentState { Created, Starting, Running, Stopping, Stopped, Failed }
public enum ResourceState    { Created, Starting, Running, Stopping, Stopped, Failed }
// Running means started AND ready.

public interface IResourceHandle
{
    string Name { get; }
    ResourceState State { get; }
}

public interface IIntegrationEnvironment : IAsyncDisposable
{
    EnvironmentState State { get; }
    IReadOnlyCollection<IResourceHandle> Resources { get; }

    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
    Task WaitUntilReadyAsync(CancellationToken cancellationToken = default);

    T GetResource<T>() where T : IResourceHandle;              // throws if zero or several
    T GetResource<T>(string name) where T : IResourceHandle;
}

public interface IIntegrationEnvironmentBuilder
{
    IIntegrationEnvironmentBuilder WithTimeout(TimeSpan timeout);
    IIntegrationEnvironmentBuilder WithShutdownTimeout(TimeSpan timeout);
    IIntegrationEnvironmentBuilder WithStartupParallelism(int maxDegree);
    IIntegrationEnvironmentBuilder WithLoggerFactory(ILoggerFactory loggerFactory);
    IIntegrationEnvironmentBuilder WithTimeProvider(TimeProvider timeProvider);
    IIntegrationEnvironmentBuilder AddResource(
        string name, Func<ResourceContext, IIntegrationResource> factory);

    Task<IIntegrationEnvironment> BuildAsync(CancellationToken cancellationToken = default);
    Task<IIntegrationEnvironment> BuildAndStartAsync(CancellationToken cancellationToken = default);
}
```

```csharp
namespace Dotnetstore.IntegrationFlow.Providers;

public interface IIntegrationResource : IResourceHandle
{
    IReadOnlyCollection<string> Dependencies { get; }
    ReadinessOptions Readiness { get; }

    Task StartAsync(CancellationToken cancellationToken);
    Task<ReadinessResult> CheckReadinessAsync(CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);   // idempotent; safe after partial or no start
}

public abstract class ResourceContext                  // implemented by the Engine
{
    public abstract string Name { get; }
    public abstract ResourceState State { get; }                    // written by the Engine only
    public abstract ILoggerFactory LoggerFactory { get; }
    public abstract TimeProvider TimeProvider { get; }
    public abstract T GetDependency<T>(string name) where T : IResourceHandle;
}

public sealed record ReadinessResult(bool IsReady, string? Description = null, Exception? Error = null);
public sealed record ReadinessOptions(TimeSpan Interval, TimeSpan Timeout);
```

Exceptions: `IntegrationFlowException` (base), `ResourceGraphException` (duplicate, missing, cycle), `EnvironmentStartupException` (all resource failures), `ResourceStartupException`, `ReadinessTimeoutException` (with last probe result), `ResourceShutdownException`, `EnvironmentShutdownException`. `EventAssertionException` lives in Testing.

`IntegrationEnvironment.CreateBuilder()` is in Engine.

## 6. Environment lifecycle

```text
Created ──Start──> Starting ──all ready──> Running ──Stop──> Stopping ──> Stopped
                      │                                         │
                      └── failure or cancellation ──> Failed <──┘ cleanup errors
```

| Call | Created | Starting | Running | Stopping | Stopped | Failed |
|---|---|---|---|---|---|---|
| `StartAsync` | start | throw | no-op | throw | throw | throw |
| `StopAsync` | to Stopped | cancel start, then clean up | stop | await same stop | no-op | retry leftover cleanup |
| `WaitUntilReadyAsync` | throw | await start | return | throw | throw | throw |

Environments are single-use; there is no restart.

**Ownership.** The environment owns every resource added to it and is the only thing that stops them. Callers must not stop or dispose resource handles. Attached external resources (for example Aspire) implement `StopAsync` as a no-op.

**Partial startup failure.**
1. The first failure cancels the other in-flight starts.
2. All in-flight starts are awaited, so nothing is still being created during cleanup.
3. Every resource that was started or attempted is stopped in reverse dependency order.
4. State becomes `Failed`; `EnvironmentStartupException` carries the original failures and any cleanup errors.

`BuildAndStartAsync` also disposes the environment before throwing, since the caller never receives it.

**Cancellation and timeouts.**
- Cancelling `StartAsync` cleans up as above and throws `OperationCanceledException`.
- Exceeding the startup timeout throws `EnvironmentStartupException`, so it is distinguishable from caller cancellation.
- Cleanup never uses the cancelled token. Each resource stop has its own shutdown timeout, which also bounds the wait for in-flight starts.
- Cancelling a `StopAsync` call abandons the wait only. Teardown continues.

**Disposal.** `DisposeAsync` is idempotent, safe in any state, and calls the same stop path. It logs cleanup errors instead of throwing, so it does not hide a test failure. Explicit `StopAsync` throws them. The Testcontainers resource reaper stays enabled as the backstop for killed processes.

**Concurrency.** One lock guards state transitions and the in-flight start and stop tasks. No I/O runs while it is held.

## 7. Dependency graph

- Edges come from `Dependencies`, matched by resource name (ordinal, case-insensitive).
- `BuildAsync` runs every factory, then validates: duplicate names, missing dependencies, self-dependencies and cycles. A cycle error shows the path (`a -> b -> c -> a`). Factories must not perform I/O.
- `GetDependency<T>` works from `StartAsync` onwards, and only for declared dependencies.
- Scheduling is per node, not per level: a resource starts as soon as its own dependencies are ready.
- A semaphore limits concurrent start-plus-readiness work. Default: 4.
- Shutdown mirrors this: a resource stops after all its dependents have stopped. One failed stop does not prevent the others.

## 8. DI registration

- The builder is the primary API. No container or `IHost` is required.
- `ILoggerFactory` and `TimeProvider` are passed to the builder, with null and system defaults.
- Providers register through `With…()` extension methods on `IIntegrationEnvironmentBuilder`.
- `services.AddIntegrationFlow(...)` is **not** in the MVP. No requirement for it exists yet. It can be added to Engine later without breaking changes.
- Hosting and Options packages are not needed in Core or Engine.

## 9. Testing and messaging API

Design targets, to be refined in Sprints 4 and 5.

```csharp
var rabbit = environment.GetResource<RabbitMqResource>();

// Bound and confirmed by the broker when this returns.
await using var observer = await rabbit.Messages.ObserveAsync(
    o => o.Bind<OrderCreated>(exchange: "orders", routingKey: "order.created"), ct);

await client.PostAsJsonAsync("/orders", request, ct);

await observer.ShouldContain<OrderCreated>()
    .Where(x => x.OrderId == orderId)
    .Within(TimeSpan.FromSeconds(10))
    .VerifyAsync(ct);
```

- Core holds the minimal contracts (`ObservedMessage`, a readable message log). Testing holds the assertion engine. RabbitMQ implements the contracts. Neither references the other.
- Each observer uses its own exclusive, auto-delete queue and records everything it receives.
- `Within` bounds the wait. `ShouldNotContain` and `Exactly` observe the whole window, so absence is only claimed for that window.
- Ordering is only claimed for messages received by one observer queue.
- `environment.Events` and `environment.Messaging` are left out until a second message source exists.

**xUnit.** `IntegrationEnvironmentFixture` implements `IAsyncLifetime`. Users override `Configure(builder)` and use it as a class, collection or assembly fixture. A per-test environment is plain `await using`. No custom runner.

## 10. Unit testing strategy

- No Docker for Core, Engine and Testing tests.
- A `FakeResource` with `TaskCompletionSource` gates controls exactly when start, readiness and stop complete or fail.
- `FakeTimeProvider` drives timeouts and polling. No test waits on real time. The Engine's polling delay goes through `TimeProvider`.
- Required cases: every cell of the lifecycle table; failure at each graph position; cancellation during start and readiness; stop during start; concurrent stop; double dispose; parallelism limit; reverse shutdown order; cycle paths.
- Provider tests use real containers and are tagged so they can be run separately.
- Architecture tests enforce the reference table in §3.

## 11. Milestones

| # | Deliverable | Done when |
|---|---|---|
| M0 | Git, solution, SDK and package files, empty projects, ADRs for D1–D9, CI build | Build and test run are green |
| M1 | Core contracts, states, exceptions | Public API reviewed; unit tests pass |
| M2 | Engine: builder, graph, lifecycle, readiness, cleanup | All §10 cases pass without Docker |
| M3 | PostgreSQL provider with Respawn reset | Container tests pass; no leftover containers |
| M4 | RabbitMQ provider: publish, observe, correlation | Container tests pass, including observe-then-publish |
| M5 | Testing assertions, xUnit adapter, OrderWorkflow sample | The §17 acceptance scenario passes repeatedly |
| M6 | Diagnostics, hardening, docs, packaging (MinVer, PublicApiAnalyzers) | Release candidate; publishing waits for explicit approval |

MassTransit (spec Sprint 6) moves after M6; see [ADR 0016](decisions/0016-masstransit-v8-and-observers.md).

## Decisions taken (2026-11-28)

1. Deviations D1–D9 are approved.
2. The prefix is `Dotnetstore.IntegrationFlow.*`.
3. MassTransit is deferred past the MVP. Decided later: v8, see [ADR 0016](decisions/0016-masstransit-v8-and-observers.md).
4. The repository is <https://github.com/hasse29/Dotnetstore.IntegrationFlow>.
