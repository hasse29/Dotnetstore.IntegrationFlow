using Dotnetstore.IntegrationFlow.Messaging;

namespace Dotnetstore.IntegrationFlow.Testing;

/// <summary>Assertions over the messages an observer has recorded.</summary>
public static class MessageLogAssertions
{
    /// <summary>Expects a <typeparamref name="T"/> to be observed, now or before the timeout.</summary>
    public static EventAssertion<T> ShouldContain<T>(this IMessageLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        return new EventAssertion<T>(log, expected: 1, exact: false);
    }

    /// <summary>
    /// Expects no <typeparamref name="T"/> during a window, which must be set with
    /// <see cref="EventAssertion{T}.Within"/>.
    /// </summary>
    public static EventAssertion<T> ShouldNotContain<T>(this IMessageLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        return new EventAssertion<T>(log, expected: 0, exact: true);
    }

    /// <summary>
    /// Expects messages in a given order. Other messages may come in between. Only the order within
    /// one observer is meaningful.
    /// </summary>
    public static OrderedEventAssertion ShouldContainInOrder(this IMessageLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        return new OrderedEventAssertion(log);
    }

    /// <summary>Waits for the first <typeparamref name="T"/> that matches.</summary>
    /// <exception cref="EventAssertionException">None was observed in time.</exception>
    public static async Task<T> WaitForAsync<T>(
        this IMessageLog log,
        Func<T, bool>? condition = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var assertion = log.ShouldContain<T>();

        if (condition is not null)
        {
            assertion.Where(condition);
        }

        if (timeout is { } window)
        {
            assertion.Within(window);
        }

        var matches = await assertion.VerifyAsync(cancellationToken).ConfigureAwait(false);
        return matches[0];
    }
}
