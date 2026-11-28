using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;

namespace Dotnetstore.IntegrationFlow.Messaging;

/// <summary>An append-only message list that readers can follow. Compiled into each adapter.</summary>
/// <param name="observation">What an entry means, as reported with the metric.</param>
/// <param name="describeFailure">Turns the failure that ended the log into the exception readers get.</param>
internal sealed class MessageLog(string observation, Func<Exception, Exception>? describeFailure = null) : IMessageLog
{
    private static readonly Counter<long> Observed =
        new Meter(IntegrationFlowDiagnostics.MeterName).CreateCounter<long>("integrationflow.messages.observed");

    private readonly Lock _gate = new();
    private readonly List<ObservedMessage> _messages = [];
    private TaskCompletionSource _changed = NewSignal();
    private bool _completed;
    private Exception? _failure;

    public IReadOnlyList<ObservedMessage> Messages
    {
        get
        {
            lock (_gate)
            {
                return _messages.ToArray();
            }
        }
    }

    public void Add(ObservedMessage message) => Change(() =>
    {
        _messages.Add(message);
        Count(message);
    });

    /// <summary>Ends the log. The first call decides whether it ended with a failure.</summary>
    public void Complete(Exception? failure = null) => Change(() =>
    {
        _completed = true;
        _failure = failure;
    });

    public async IAsyncEnumerable<ObservedMessage> ReadAllAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var index = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ObservedMessage? next = null;
            Task? changed = null;

            lock (_gate)
            {
                if (index < _messages.Count)
                {
                    next = _messages[index++];
                }
                else if (!_completed)
                {
                    changed = _changed.Task;
                }
                else if (_failure is not null)
                {
                    throw describeFailure?.Invoke(_failure) ?? _failure;
                }
                else
                {
                    yield break;
                }
            }

            if (next is not null)
            {
                yield return next;
            }
            else
            {
                await changed!.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // Types only: names of exchanges and queues are often unique to a test run.
    private void Count(ObservedMessage message)
    {
        var tags = new System.Diagnostics.TagList { { "integrationflow.observation", observation } };

        if ((message.Failure ?? message.PayloadError) is { } error)
        {
            tags.Add("error.type", error.GetType().FullName);
        }

        Observed.Add(1, tags);
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void Change(Action change)
    {
        TaskCompletionSource signal;

        lock (_gate)
        {
            if (_completed)
            {
                return;
            }

            change();
            signal = _changed;
            _changed = NewSignal();
        }

        signal.SetResult();
    }
}
