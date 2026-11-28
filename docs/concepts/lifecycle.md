# Environment lifecycle

An environment owns its resources. Create it, use it, dispose it; it cannot be restarted.

```csharp
await using var environment = await builder.BuildAndStartAsync(cancellationToken);
```

Or in steps: `BuildAsync`, then `StartAsync`.

- **Order:** a resource starts when its dependencies are ready. Independent resources start in parallel, four at a time by default (`WithStartupParallelism`).
- **Ready:** `StartAsync` completes only when every resource passes its readiness probe, not merely when its container runs.
- **Failure:** the first failure cancels the other starts. Everything attempted is stopped, and `EnvironmentStartupException` lists the causes.
- **Timeout:** startup is limited to 2 minutes by default (`WithTimeout`). Pulling an image for the first time counts.
- **Cancellation:** cancelling `StartAsync` cleans up. Cancelling `StopAsync` only stops waiting; teardown continues.
- **Shutdown:** reverse dependency order. Each resource has 1 minute (`WithShutdownTimeout`).
- **Disposal:** `DisposeAsync` logs cleanup errors instead of throwing, so it does not hide a test failure. Call `StopAsync` if you want them thrown.

A resource that ignores cancellation is abandoned after the shutdown timeout and may leak. Testcontainers' resource reaper removes containers left behind by a killed process.
