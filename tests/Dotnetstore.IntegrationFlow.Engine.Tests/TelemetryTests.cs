using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow.Engine.Tests;

/// <summary>
/// Listeners are process-wide and other tests run in parallel, so every test filters on resource
/// names that only it uses.
/// </summary>
public sealed class TelemetryTests : IDisposable
{
    private readonly string _name = $"telemetry-{Guid.NewGuid():N}";
    private readonly ConcurrentQueue<Activity> _activities = new();
    private readonly ConcurrentQueue<(string Instrument, Dictionary<string, object?> Tags)> _measurements = new();
    private readonly ActivityListener _activityListener;
    private readonly MeterListener _meterListener = new();

    public TelemetryTests()
    {
        _activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == IntegrationFlowDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = _activities.Enqueue,
        };
        ActivitySource.AddActivityListener(_activityListener);

        _meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == IntegrationFlowDiagnostics.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _meterListener.SetMeasurementEventCallback<double>((instrument, _, tags, _) => Record(instrument, tags));
        _meterListener.SetMeasurementEventCallback<long>((instrument, _, tags, _) => Record(instrument, tags));
        _meterListener.Start();
    }

    public void Dispose()
    {
        _activityListener.Dispose();
        _meterListener.Dispose();
    }

    [Fact]
    public async Task A_lifecycle_produces_nested_activities_and_durations()
    {
        var builder = IntegrationEnvironment.CreateBuilder();
        new FakeResource(_name).Register(builder);

        await using (await builder.BuildAndStartAsync(Test.Token))
        {
        }

        var activities = Activities();
        Assert.Equal(
            ["resource.readiness", "resource.start", "resource.stop"],
            activities.Select(activity => activity.OperationName).Order());
        var start = activities.Single(activity => activity.OperationName == "resource.start");
        Assert.Equal("environment.start", start.Parent?.OperationName);
        Assert.Equal(
            ["integrationflow.resource.readiness.duration", "integrationflow.resource.start.duration"],
            Instruments().Order());
    }

    [Fact]
    public async Task A_failure_is_marked_without_its_message()
    {
        var builder = IntegrationEnvironment.CreateBuilder();
        new FakeResource(_name).Register(builder).OnStart =
            _ => throw new InvalidOperationException("password=hunter2");

        await Assert.ThrowsAsync<EnvironmentStartupException>(() => builder.BuildAndStartAsync(Test.Token));

        var start = Activities().Single(activity => activity.OperationName == "resource.start");
        Assert.Equal(ActivityStatusCode.Error, start.Status);
        Assert.Equal(typeof(InvalidOperationException).FullName, start.GetTagItem("error.type"));
        Assert.Null(start.StatusDescription);
        Assert.DoesNotContain(start.TagObjects, tag => $"{tag.Value}".Contains("hunter2", StringComparison.Ordinal));
        Assert.Contains("integrationflow.resource.failures", Instruments());
    }

    private Activity[] Activities() =>
        _activities.Where(activity => Equals(activity.GetTagItem(EngineTelemetry.ResourceNameTag), _name)).ToArray();

    private IEnumerable<string> Instruments() =>
        _measurements
            .Where(measurement => Equals(measurement.Tags.GetValueOrDefault(EngineTelemetry.ResourceNameTag), _name))
            .Select(measurement => measurement.Instrument);

    private void Record(Instrument instrument, ReadOnlySpan<KeyValuePair<string, object?>> tags) =>
        _measurements.Enqueue((instrument.Name, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value)));
}
