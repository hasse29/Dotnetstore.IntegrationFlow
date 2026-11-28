namespace Dotnetstore.IntegrationFlow.Testing;

/// <summary>
/// Waits for state that changes some time after the action that caused it, such as a row written by
/// a consumer.
/// </summary>
public static class Eventually
{
    /// <summary>Expects <paramref name="condition"/> to become true.</summary>
    /// <param name="condition">
    /// Checks once and must not change anything. An exception counts as "not yet".
    /// </param>
    public static EventuallyAssertion That(Func<CancellationToken, Task<bool>> condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return new EventuallyAssertion(condition);
    }
}

/// <summary>Polls a condition until it is true or a timeout passes.</summary>
public sealed class EventuallyAssertion
{
    private readonly Func<CancellationToken, Task<bool>> _condition;
    private string _description = "the condition to become true";
    private TimeSpan _timeout = TimeSpan.FromSeconds(10);
    private TimeSpan _interval = TimeSpan.FromMilliseconds(100);
    private TimeProvider _timeProvider = TimeProvider.System;

    internal EventuallyAssertion(Func<CancellationToken, Task<bool>> condition) => _condition = condition;

    /// <summary>Names what is expected, for the failure message.</summary>
    public EventuallyAssertion DescribedAs(string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        _description = description;
        return this;
    }

    /// <summary>Sets the timeout. Default: 10 seconds.</summary>
    public EventuallyAssertion Within(TimeSpan timeout)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        _timeout = timeout;
        return this;
    }

    /// <summary>Sets the pause between checks. Default: 100 milliseconds.</summary>
    public EventuallyAssertion PollingEvery(TimeSpan interval)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);
        _interval = interval;
        return this;
    }

    /// <summary>Sets the clock that measures the timeout and the pauses.</summary>
    public EventuallyAssertion WithTimeProvider(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
        return this;
    }

    /// <summary>Checks until the condition is true.</summary>
    /// <exception cref="EventuallyAssertionException">The timeout passed first.</exception>
    public async Task VerifyAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // The description is free text written by the test, so it is not recorded.
        using var telemetry = AssertionTelemetry.Start("eventually", subject: null);
        using var timeout = new CancellationTokenSource(_timeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var token = linked.Token;
        var checks = 0;
        Exception? lastError = null;

        while (!token.IsCancellationRequested)
        {
            try
            {
                checks++;

                // WaitAsync bounds conditions that ignore the token.
                if (await _condition(token).WaitAsync(token).ConfigureAwait(false))
                {
                    telemetry.Passed();
                    return;
                }

                lastError = null;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                lastError = exception;
            }

            try
            {
                await Task.Delay(_interval, _timeProvider, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        var error = lastError is null ? string.Empty : $" The last check failed: {lastError.Message}";
        throw new EventuallyAssertionException(
            $"Waited {_timeout} for {_description}, checking {checks} time(s).{error}",
            lastError);
    }
}

/// <summary>A condition did not become true in time.</summary>
public sealed class EventuallyAssertionException(string message, Exception? innerException = null)
    : IntegrationFlowException(message, innerException);
