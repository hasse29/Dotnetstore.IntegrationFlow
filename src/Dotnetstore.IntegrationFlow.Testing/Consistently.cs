namespace Dotnetstore.IntegrationFlow.Testing;

/// <summary>
/// Checks that state stays as it is, such as rows that a refused request must not delete.
/// </summary>
public static class Consistently
{
    /// <summary>Expects <paramref name="condition"/> to stay true.</summary>
    /// <param name="condition">
    /// Checks once and must not change anything. An exception fails the assertion.
    /// </param>
    public static ConsistentlyAssertion That(Func<CancellationToken, Task<bool>> condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return new ConsistentlyAssertion(condition);
    }
}

/// <summary>Polls a condition for a period during which it must always be true.</summary>
/// <remarks>
/// Success means that every check was true, not that nothing happened between two checks or after
/// the period.
/// </remarks>
public sealed class ConsistentlyAssertion
{
    // How long one check may take, unless the period is longer.
    private static readonly TimeSpan MinimumCheckLimit = TimeSpan.FromSeconds(10);

    private readonly Func<CancellationToken, Task<bool>> _condition;
    private string _description = "the condition to stay true";
    private TimeSpan? _duration;
    private TimeSpan _interval = TimeSpan.FromMilliseconds(100);
    private TimeProvider _timeProvider = TimeProvider.System;

    internal ConsistentlyAssertion(Func<CancellationToken, Task<bool>> condition) => _condition = condition;

    /// <summary>Names what is expected, for the failure message.</summary>
    public ConsistentlyAssertion DescribedAs(string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        _description = description;
        return this;
    }

    /// <summary>Sets how long the condition must stay true. Required.</summary>
    public ConsistentlyAssertion For(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        _duration = duration;
        return this;
    }

    /// <summary>Sets the pause between checks. Default: 100 milliseconds.</summary>
    public ConsistentlyAssertion PollingEvery(TimeSpan interval)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);
        _interval = interval;
        return this;
    }

    /// <summary>Sets the clock that measures the period and the pauses.</summary>
    public ConsistentlyAssertion WithTimeProvider(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
        return this;
    }

    /// <summary>Checks at once, then repeatedly, and one last time when the period has passed.</summary>
    /// <exception cref="ConsistentlyAssertionException">
    /// A check returned false, threw, or did not finish.
    /// </exception>
    /// <exception cref="InvalidOperationException"><see cref="For"/> has not been called.</exception>
    public async Task VerifyAsync(CancellationToken cancellationToken = default)
    {
        var duration = _duration ?? throw new InvalidOperationException(
            $"Call {nameof(For)} to say how long the condition must stay true.");
        cancellationToken.ThrowIfCancellationRequested();

        // The description is free text written by the test, so it is not recorded.
        using var telemetry = AssertionTelemetry.Start("consistently", subject: null);
        var checkLimit = duration > MinimumCheckLimit ? duration : MinimumCheckLimit;
        var started = _timeProvider.GetTimestamp();

        for (var check = 1; ; check++)
        {
            var isLast = _timeProvider.GetElapsedTime(started) >= duration;

            using (var timeout = new CancellationTokenSource(checkLimit, _timeProvider))
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token))
            {
                bool held;

                try
                {
                    // WaitAsync bounds conditions that ignore the token.
                    held = await _condition(linked.Token).WaitAsync(linked.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException exception) when (timeout.IsCancellationRequested)
                {
                    throw Failure(duration, check, started, $"did not finish within {checkLimit}.", exception);
                }
                catch (Exception exception)
                {
                    throw Failure(duration, check, started, $"failed: {exception.Message}", exception);
                }

                if (!held)
                {
                    throw Failure(duration, check, started, "returned false.", innerException: null);
                }
            }

            if (isLast)
            {
                telemetry.Passed();
                return;
            }

            var remaining = duration - _timeProvider.GetElapsedTime(started);

            if (remaining > TimeSpan.Zero)
            {
                await Task
                    .Delay(remaining < _interval ? remaining : _interval, _timeProvider, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }

    private ConsistentlyAssertionException Failure(
        TimeSpan duration,
        int check,
        long started,
        string outcome,
        Exception? innerException) =>
        new(
            $"Expected {_description} for {duration}, but check {check}, " +
            $"{_timeProvider.GetElapsedTime(started)} after the first, {outcome}",
            innerException);
}

/// <summary>A condition did not stay true.</summary>
public sealed class ConsistentlyAssertionException(string message, Exception? innerException = null)
    : IntegrationFlowException(message, innerException);
