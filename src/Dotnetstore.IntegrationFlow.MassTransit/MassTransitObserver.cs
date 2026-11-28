using Dotnetstore.IntegrationFlow.Messaging;

namespace Dotnetstore.IntegrationFlow.MassTransit;

/// <summary>
/// Records what a MassTransit bus in this process publishes and consumes. Create one, register it
/// with <c>AddMassTransitObserver</c> before the application starts, and assert on its logs.
/// </summary>
/// <remarks>
/// The logs say different things: published is not delivered, and delivered is not processed. The
/// order of entries in one log says nothing about their order relative to another log.
/// </remarks>
public sealed class MassTransitObserver : IDisposable
{
    private readonly MessageLog _published = new();
    private readonly MessageLog _consumed = new();
    private readonly MessageLog _faulted = new();

    /// <summary>Creates an observer with empty logs.</summary>
    public MassTransitObserver() => Recorder = new Recorder(_published, _consumed, _faulted);

    /// <summary>
    /// Messages the bus has published, including the <c>Fault&lt;T&gt;</c> events MassTransit publishes
    /// itself. Sent messages are not included.
    /// </summary>
    public IMessageLog Published => _published;

    /// <summary>
    /// Messages a consumer has finished successfully, one entry for each consumer.
    /// <see cref="ObservedMessage.ConsumerName"/> names it.
    /// </summary>
    public IMessageLog Consumed => _consumed;

    /// <summary>
    /// Messages that could not be handled, after any retries.
    /// <see cref="ObservedMessage.Failure"/> says why.
    /// </summary>
    public IMessageLog Faulted => _faulted;

    internal Recorder Recorder { get; }

    /// <summary>Ends the logs. What they have recorded stays readable.</summary>
    public void Dispose()
    {
        _published.Complete();
        _consumed.Complete();
        _faulted.Complete();
    }
}
