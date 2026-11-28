using System.Collections.Concurrent;
using Dotnetstore.IntegrationFlow.Providers;
using Microsoft.Extensions.Time.Testing;

namespace Dotnetstore.IntegrationFlow.Engine.Tests;

/// <summary>A one-shot signal used to control and observe asynchronous steps.</summary>
internal sealed class Gate
{
    private readonly TaskCompletionSource _source = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool IsOpen => _source.Task.IsCompleted;

    public Task Wait => _source.Task;

    /// <summary>Waits for the signal, failing instead of hanging.</summary>
    public Task Reached() => _source.Task.WaitAsync(Test.HangGuard, TestContext.Current.CancellationToken);

    public void Open() => _source.TrySetResult();
}

internal static class Test
{
    public static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(10);

    public static CancellationToken Token => TestContext.Current.CancellationToken;
}

/// <summary>A resource whose every step can be blocked, failed and observed.</summary>
internal sealed class FakeResource : IIntegrationResource
{
    private ResourceContext _context = null!;
    private int _startCount;
    private int _stopCount;
    private int _probeCount;

    public FakeResource(string name, params string[] dependencies)
    {
        Name = name;
        Dependencies = dependencies;
    }

    public string Name { get; private set; }

    public ResourceState State => _context.State;

    public IReadOnlyCollection<string> Dependencies { get; }

    public ReadinessOptions Readiness { get; set; } = ReadinessOptions.Default;

    public ConcurrentQueue<string>? Journal { get; set; }

    public Gate StartEntered { get; } = new();

    public Gate StopEntered { get; } = new();

    public Func<CancellationToken, Task> OnStart { get; set; } = _ => Task.CompletedTask;

    public Func<CancellationToken, Task> OnStop { get; set; } = _ => Task.CompletedTask;

    public Func<CancellationToken, Task<ReadinessResult>> OnProbe { get; set; } =
        _ => Task.FromResult(ReadinessResult.Ready);

    public int StartCount => _startCount;

    public int StopCount => _stopCount;

    public int ProbeCount => _probeCount;

    public ResourceContext Context => _context;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _startCount);
        Journal?.Enqueue($"start:{Name}");
        StartEntered.Open();
        await OnStart(cancellationToken);
    }

    public Task<ReadinessResult> CheckReadinessAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _probeCount);
        return OnProbe(cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _stopCount);
        Journal?.Enqueue($"stop:{Name}");
        StopEntered.Open();
        await OnStop(cancellationToken);
    }

    /// <summary>Makes start block until the returned gate opens or the start is cancelled.</summary>
    public Gate BlockStart()
    {
        var gate = new Gate();
        OnStart = token => gate.Wait.WaitAsync(token);
        return gate;
    }

    public Gate BlockStop()
    {
        var gate = new Gate();
        OnStop = token => gate.Wait.WaitAsync(token);
        return gate;
    }

    public FakeResource Register(IIntegrationEnvironmentBuilder builder)
    {
        builder.AddResource(Name, context =>
        {
            _context = context;
            Name = context.Name;
            return this;
        });
        return this;
    }
}

/// <summary>Lets a test wait until a timer exists before advancing time.</summary>
internal sealed class ObservableTimeProvider : FakeTimeProvider
{
    private readonly ConcurrentDictionary<TimeSpan, Gate> _timers = new();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        _timers.GetOrAdd(dueTime, _ => new Gate()).Open();
        return timer;
    }

    public Task TimerCreated(TimeSpan dueTime) => _timers.GetOrAdd(dueTime, _ => new Gate()).Reached();
}
