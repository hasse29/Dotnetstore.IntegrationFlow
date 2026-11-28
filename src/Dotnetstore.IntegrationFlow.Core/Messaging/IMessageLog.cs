namespace Dotnetstore.IntegrationFlow.Messaging;

/// <summary>Everything an observer has received, in the order it arrived.</summary>
public interface IMessageLog
{
    /// <summary>A snapshot of the messages received so far.</summary>
    IReadOnlyList<ObservedMessage> Messages { get; }

    /// <summary>
    /// Enumerates all messages from the first one, then waits for new ones. The enumeration ends
    /// when the observer is disposed. Reading does not remove messages, so every call sees them all.
    /// </summary>
    /// <param name="cancellationToken">Stops waiting. Use it to bound the wait.</param>
    /// <exception cref="IntegrationFlowException">
    /// Observation broke, so messages may have been missed.
    /// </exception>
    IAsyncEnumerable<ObservedMessage> ReadAllAsync(CancellationToken cancellationToken = default);
}
