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
    private readonly MessageLog _published = new("published");
    private readonly MessageLog _consumed = new("consumed");
    private readonly MessageLog _faulted = new("faulted");
    private readonly MessageLog _attempts = new("attempt");
    private readonly MessageLog _outboxDelivered = new("outbox");

    /// <summary>Creates an observer with empty logs.</summary>
    public MassTransitObserver() =>
        Recorder = new Recorder(_published, _consumed, _faulted, _attempts, _outboxDelivered);

    /// <summary>
    /// Messages the bus has published, except through the Entity Framework outbox, including the <c>Fault&lt;T&gt;</c> events MassTransit publishes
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

    /// <summary>
    /// One entry each time a consumer has run, including retries and redeliveries.
    /// <see cref="ObservedMessage.ConsumerName"/> names it, and <see cref="ObservedMessage.Failure"/>
    /// is set when that attempt threw. Only consumers on endpoints created by
    /// <c>ConfigureEndpoints</c> are counted.
    /// </summary>
    public IMessageLog Attempts => _attempts;

    /// <summary>
    /// Messages the Entity Framework outbox has handed to the transport, whether they were published
    /// or sent. These are not in <see cref="Published"/>.
    /// </summary>
    public IMessageLog OutboxDelivered => _outboxDelivered;

    internal Recorder Recorder { get; }

    /// <summary>Ends the logs. What they have recorded stays readable.</summary>
    public void Dispose()
    {
        _published.Complete();
        _consumed.Complete();
        _faulted.Complete();
        _attempts.Complete();
        _outboxDelivered.Complete();
    }
}
