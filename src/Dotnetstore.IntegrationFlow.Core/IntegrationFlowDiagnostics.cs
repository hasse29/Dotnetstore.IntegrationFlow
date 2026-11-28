namespace Dotnetstore.IntegrationFlow;

/// <summary>
/// Names under which traces and metrics are published, for OpenTelemetry or any other listener.
/// Nothing is collected unless something listens.
/// </summary>
public static class IntegrationFlowDiagnostics
{
    /// <summary>The name of the <see cref="System.Diagnostics.ActivitySource"/>.</summary>
    public const string ActivitySourceName = "Dotnetstore.IntegrationFlow";

    /// <summary>The name of the <see cref="System.Diagnostics.Metrics.Meter"/>.</summary>
    public const string MeterName = "Dotnetstore.IntegrationFlow";
}
