using System.Text;
using Dotnetstore.IntegrationFlow.Messaging;

namespace Dotnetstore.IntegrationFlow.Testing;

/// <summary>
/// An assertion about the messages of type <typeparamref name="T"/> in a message log. Configure it,
/// then call <see cref="VerifyAsync"/>.
/// </summary>
public sealed class EventAssertion<T>
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly IMessageLog _log;
    private readonly List<Func<T, bool>> _conditions = [];
    private readonly List<Func<ObservedMessage, bool>> _messageConditions = [];
    private bool _ignoreUnreadable;
    private int _expected = 1;
    private bool _exact;
    private string? _correlationId;
    private TimeSpan? _window;
    private TimeProvider _timeProvider = TimeProvider.System;

    internal EventAssertion(IMessageLog log, int expected, bool exact)
    {
        _log = log;
        _expected = expected;
        _exact = exact;
    }

    /// <summary>Counts only payloads that satisfy <paramref name="condition"/>.</summary>
    public EventAssertion<T> Where(Func<T, bool> condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        _conditions.Add(condition);
        return this;
    }

    /// <summary>Counts only messages whose metadata, such as headers, satisfies <paramref name="condition"/>.</summary>
    public EventAssertion<T> WhereMessage(Func<ObservedMessage, bool> condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        _messageConditions.Add(condition);
        return this;
    }

    /// <summary>Counts only messages with this correlation identifier.</summary>
    public EventAssertion<T> WithCorrelationId(string correlationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        _correlationId = correlationId;
        return this;
    }

    /// <summary>
    /// Lets <see cref="Exactly"/> and absence assertions pass although the log has messages that could
    /// not be read. Use it when those messages cannot be the ones counted.
    /// </summary>
    /// <remarks>
    /// Such a message has a <see cref="ObservedMessage.PayloadError"/>, and its type and content are
    /// unknown. <see cref="WithCorrelationId"/> and <see cref="WhereMessage"/> already leave out the
    /// ones they do not match.
    /// </remarks>
    public EventAssertion<T> IgnoringUnreadableMessages()
    {
        _ignoreUnreadable = true;
        return this;
    }

    /// <summary>Requires exactly <paramref name="count"/> matches during the whole window.</summary>
    public EventAssertion<T> Exactly(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        _expected = count;
        _exact = true;
        return this;
    }

    /// <summary>Requires <paramref name="count"/> matches or more.</summary>
    public EventAssertion<T> AtLeast(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        _expected = count;
        _exact = false;
        return this;
    }

    /// <summary>
    /// Sets how long to observe. Defaults to 10 seconds when waiting for messages. It is required
    /// for <c>ShouldNotContain</c> and <see cref="Exactly"/>, which always use the whole window.
    /// </summary>
    public EventAssertion<T> Within(TimeSpan window)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        _window = window;
        return this;
    }

    /// <summary>Sets the clock that measures the window.</summary>
    public EventAssertion<T> WithTimeProvider(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
        return this;
    }

    /// <summary>Runs the assertion.</summary>
    /// <returns>The matching payloads, in the order they were observed.</returns>
    /// <exception cref="EventAssertionException">The expectation was not met.</exception>
    /// <exception cref="InvalidOperationException">A required window is missing.</exception>
    /// <exception cref="IntegrationFlowException">Observation broke.</exception>
    public async Task<IReadOnlyList<T>> VerifyAsync(CancellationToken cancellationToken = default)
    {
        if (_exact && _window is null)
        {
            throw new InvalidOperationException(
                "Absence and exact counts can only be claimed for a period of time. Call Within(...).");
        }

        var window = _window ?? DefaultTimeout;
        using var telemetry = AssertionTelemetry.Start("event", typeof(T).Name);
        var ended = await ReadAsync(window, cancellationToken).ConfigureAwait(false);

        // Judged on the full log, so that nothing recorded is skipped when the window closes.
        var observed = _log.Messages;
        var matches = observed.Where(Matches).Select(message => (T)message.Payload!).ToArray();
        var satisfied = _exact ? matches.Length == _expected : matches.Length >= _expected;

        if (ended && _exact && matches.Length <= _expected)
        {
            throw Failure(window, matches.Length, observed, "Observation ended before the window had passed.");
        }

        if (!satisfied)
        {
            throw Failure(window, matches.Length, observed, note: null);
        }

        // A count is only exact if no message that could not be read might belong to it.
        if (_exact && !_ignoreUnreadable && observed.Count(MayBeAMatch) is var unreadable and > 0)
        {
            throw Failure(
                window,
                matches.Length,
                observed,
                $"{unreadable} message(s) could not be read, so they may be matches. " +
                $"If they cannot be, call {nameof(IgnoringUnreadableMessages)}().");
        }

        telemetry.Passed();
        return matches;
    }

    // Reads until the verdict cannot change or the window closes. Returns true if the log ended first.
    private async Task<bool> ReadAsync(TimeSpan window, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(window, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var count = 0;

        try
        {
            await foreach (var message in _log.ReadAllAsync(linked.Token).ConfigureAwait(false))
            {
                if (!Matches(message))
                {
                    continue;
                }

                count++;

                if (_exact ? count > _expected : count >= _expected)
                {
                    return false;
                }
            }
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }

        return true;
    }

    private bool Matches(ObservedMessage message) =>
        message.Payload is T payload
        && MatchesMetadata(message)
        && _conditions.TrueForAll(condition => condition(payload));

    private bool MatchesMetadata(ObservedMessage message) =>
        (_correlationId is null || message.CorrelationId == _correlationId)
        && _messageConditions.TrueForAll(condition => condition(message));

    private bool MayBeAMatch(ObservedMessage message)
    {
        if (message.Payload is not null || message.PayloadError is null)
        {
            return false;
        }

        try
        {
            return MatchesMetadata(message);
        }
#pragma warning disable CA1031 // A condition that needs the payload cannot rule the message out.
        catch (Exception)
#pragma warning restore CA1031
        {
            return true;
        }
    }

    private EventAssertionException Failure(
        TimeSpan window,
        int found,
        IReadOnlyList<ObservedMessage> observed,
        string? note)
    {
        var text = new StringBuilder()
            .Append("Expected ")
            .Append(_exact ? "exactly " : "at least ")
            .Append(_expected)
            .Append(' ')
            .Append(typeof(T).Name)
            .Append(" within ")
            .Append(window)
            .Append(", but found ")
            .Append(found)
            .Append('.');

        if (note is not null)
        {
            text.AppendLine().Append(note);
        }

        if (_correlationId is not null)
        {
            text.AppendLine().Append("Correlation ID: ").Append(_correlationId);
        }

        if (_conditions.Count + _messageConditions.Count is var conditions and > 0)
        {
            text.AppendLine().Append("Conditions: ").Append(conditions);
        }

        MessageDescription.Append(text, observed);

        return new EventAssertionException(text.ToString(), observed);
    }
}
