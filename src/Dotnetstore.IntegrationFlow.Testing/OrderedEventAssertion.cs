using System.Text;
using Dotnetstore.IntegrationFlow.Messaging;

namespace Dotnetstore.IntegrationFlow.Testing;

/// <summary>An assertion that messages are observed in a given order.</summary>
public sealed class OrderedEventAssertion
{
    private readonly IMessageLog _log;
    private readonly List<(string Name, Func<ObservedMessage, bool> Matches)> _steps = [];
    private TimeSpan _timeout = TimeSpan.FromSeconds(10);
    private TimeProvider _timeProvider = TimeProvider.System;

    internal OrderedEventAssertion(IMessageLog log) => _log = log;

    /// <summary>Expects a <typeparamref name="T"/> after the previous step.</summary>
    public OrderedEventAssertion Then<T>(Func<T, bool>? condition = null)
    {
        _steps.Add((typeof(T).Name, message => message.Payload is T payload && (condition?.Invoke(payload) ?? true)));
        return this;
    }

    /// <summary>Sets how long to wait for the whole sequence. Default: 10 seconds.</summary>
    public OrderedEventAssertion Within(TimeSpan timeout)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        _timeout = timeout;
        return this;
    }

    /// <summary>Sets the clock that measures the timeout.</summary>
    public OrderedEventAssertion WithTimeProvider(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
        return this;
    }

    /// <summary>Runs the assertion.</summary>
    /// <exception cref="EventAssertionException">The sequence was not observed.</exception>
    /// <exception cref="InvalidOperationException">No step was added.</exception>
    public async Task VerifyAsync(CancellationToken cancellationToken = default)
    {
        if (_steps.Count == 0)
        {
            throw new InvalidOperationException("Add at least one step with Then<T>().");
        }

        using var telemetry = AssertionTelemetry.Start("order", string.Join(",", _steps.Select(step => step.Name)));
        using var timeout = new CancellationTokenSource(_timeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        try
        {
            var next = 0;

            await foreach (var message in _log.ReadAllAsync(linked.Token).ConfigureAwait(false))
            {
                if (_steps[next].Matches(message) && ++next == _steps.Count)
                {
                    telemetry.Passed();
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        // Judged on the full log, so that nothing recorded is skipped when the window closes.
        var observed = _log.Messages;
        var matched = 0;

        foreach (var message in observed)
        {
            if (matched < _steps.Count && _steps[matched].Matches(message))
            {
                matched++;
            }
        }

        if (matched == _steps.Count)
        {
            telemetry.Passed();
            return;
        }

        var text = new StringBuilder()
            .Append("Expected in order: ")
            .AppendJoin(", ", _steps.Select(step => step.Name))
            .Append(" within ")
            .Append(_timeout)
            .Append('.')
            .AppendLine()
            .Append("Missing from step ")
            .Append(matched + 1)
            .Append(": ")
            .Append(_steps[matched].Name);

        MessageDescription.Append(text, observed);

        throw new EventAssertionException(text.ToString(), observed);
    }
}
