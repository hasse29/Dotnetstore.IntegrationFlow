using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Dotnetstore.IntegrationFlow.Testing;

/// <summary>
/// Records one assertion. It counts as failed unless <see cref="Passed"/> is called, which covers
/// failures, timeouts and cancellation alike.
/// </summary>
internal sealed class AssertionTelemetry : IDisposable
{
    private static readonly ActivitySource Source = new(IntegrationFlowDiagnostics.ActivitySourceName);
    private static readonly Meter Meter = new(IntegrationFlowDiagnostics.MeterName);

    private static readonly Histogram<double> Duration =
        Meter.CreateHistogram<double>("integrationflow.assertion.duration", "s");

    private readonly Activity? _activity;
    private readonly long _started = Stopwatch.GetTimestamp();
    private readonly string _kind;
    private bool _passed;

    private AssertionTelemetry(string kind, string? subject)
    {
        _kind = kind;
        _activity = Source.StartActivity("assertion");
        _activity?.SetTag("integrationflow.assertion.kind", kind);

        if (subject is not null)
        {
            _activity?.SetTag("integrationflow.assertion.subject", subject);
        }
    }

    public static AssertionTelemetry Start(string kind, string? subject) => new(kind, subject);

    public void Passed() => _passed = true;

    public void Dispose()
    {
        Duration.Record(
            Stopwatch.GetElapsedTime(_started).TotalSeconds,
            new KeyValuePair<string, object?>("kind", _kind),
            new KeyValuePair<string, object?>("outcome", _passed ? "passed" : "failed"));

        if (!_passed)
        {
            _activity?.SetStatus(ActivityStatusCode.Error);
        }

        _activity?.Dispose();
    }
}
