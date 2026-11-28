using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Dotnetstore.IntegrationFlow.Engine;

/// <summary>
/// Traces and metrics of the engine. Only resource names, durations and exception types are
/// recorded: exception messages may contain connection details.
/// </summary>
internal static class EngineTelemetry
{
    public const string ResourceNameTag = "integrationflow.resource.name";

    private static readonly ActivitySource Source = new(IntegrationFlowDiagnostics.ActivitySourceName);
    private static readonly Meter Meter = new(IntegrationFlowDiagnostics.MeterName);

    private static readonly Histogram<double> EnvironmentStartDuration =
        Meter.CreateHistogram<double>("integrationflow.environment.start.duration", "s");

    private static readonly Histogram<double> ResourceStartDuration =
        Meter.CreateHistogram<double>("integrationflow.resource.start.duration", "s", "Start including readiness.");

    private static readonly Histogram<double> ReadinessDuration =
        Meter.CreateHistogram<double>("integrationflow.resource.readiness.duration", "s");

    private static readonly Counter<long> ResourceFailures =
        Meter.CreateCounter<long>("integrationflow.resource.failures");

    private static readonly Counter<long> Timeouts = Meter.CreateCounter<long>("integrationflow.timeouts");

    public static Activity? StartActivity(string operation, string? resource = null)
    {
        var activity = Source.StartActivity(operation);

        if (resource is not null)
        {
            activity?.SetTag(ResourceNameTag, resource);
        }

        return activity;
    }

    public static void Failed(Activity? activity, Exception exception)
    {
        activity?.SetTag("error.type", exception.GetType().FullName);
        activity?.SetStatus(ActivityStatusCode.Error);
    }

    public static void EnvironmentStarted(TimeSpan elapsed, string outcome) =>
        EnvironmentStartDuration.Record(elapsed.TotalSeconds, new KeyValuePair<string, object?>("outcome", outcome));

    public static void ResourceStarted(string resource, TimeSpan elapsed) =>
        ResourceStartDuration.Record(elapsed.TotalSeconds, Resource(resource));

    public static void ResourceReady(string resource, TimeSpan elapsed) =>
        ReadinessDuration.Record(elapsed.TotalSeconds, Resource(resource));

    /// <param name="resource">The resource that failed.</param>
    /// <param name="operation">Either <c>start</c> or <c>stop</c>.</param>
    public static void ResourceFailed(string resource, string operation) =>
        ResourceFailures.Add(1, Resource(resource), new KeyValuePair<string, object?>("operation", operation));

    /// <param name="kind">What ran out of time: <c>startup</c>, <c>readiness</c> or <c>shutdown</c>.</param>
    public static void TimedOut(string kind) => Timeouts.Add(1, new KeyValuePair<string, object?>("kind", kind));

    private static KeyValuePair<string, object?> Resource(string name) => new(ResourceNameTag, name);
}
