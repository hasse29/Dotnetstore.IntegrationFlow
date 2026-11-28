namespace Dotnetstore.IntegrationFlow.Providers;

/// <summary>How a resource's readiness is polled.</summary>
public sealed record ReadinessOptions
{
    // The largest delay supported by .NET timers.
    private static readonly TimeSpan Maximum = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    /// <summary>Creates readiness options.</summary>
    /// <param name="interval">The pause between probes.</param>
    /// <param name="timeout">The time allowed for the resource to become ready after it has started.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is not positive or is too large.</exception>
    public ReadinessOptions(TimeSpan interval, TimeSpan timeout)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(interval, Maximum);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(timeout, Maximum);

        Interval = interval;
        Timeout = timeout;
    }

    /// <summary>Probe every 500 milliseconds for up to 60 seconds.</summary>
    public static ReadinessOptions Default { get; } =
        new(TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(60));

    /// <summary>The pause between probes.</summary>
    public TimeSpan Interval { get; }

    /// <summary>The time allowed for the resource to become ready.</summary>
    public TimeSpan Timeout { get; }
}
