using Dotnetstore.IntegrationFlow.Messaging;

namespace Dotnetstore.IntegrationFlow.Wolverine;

/// <summary>
/// Records what Wolverine in this process sends and handles. Create one, register it with
/// <c>AddWolverineObserver</c> before the application starts, and assert on its logs.
/// </summary>
/// <remarks>
/// <para>
/// The logs say different things: sent is not handled. The order of entries in one log says nothing
/// about their order relative to another log.
/// </para>
/// <para>
/// Only messages that pass through a queue or a transport are seen. <c>InvokeAsync</c> and messages
/// that nothing is subscribed to are not recorded. <see cref="ObservedMessage.Body"/> is always empty;
/// use the payload.
/// </para>
/// </remarks>
public sealed class WolverineObserver : IDisposable
{
    private readonly MessageLog _sent = new("sent");
    private readonly MessageLog _handled = new("handled");
    private readonly MessageLog _failed = new("failed");

    /// <summary>Creates an observer with empty logs.</summary>
    public WolverineObserver() => WireTap = new WireTap(_sent, _handled, _failed);

    /// <summary>
    /// Messages put on a local queue or handed to a transport, whether published or sent. With a
    /// transactional outbox, they appear when the outbox releases them.
    /// </summary>
    public IMessageLog Sent => _sent;

    /// <summary>Messages that were handled successfully, including after retries.</summary>
    public IMessageLog Handled => _handled;

    /// <summary>
    /// Messages Wolverine gave up on after its error handling.
    /// <see cref="ObservedMessage.Failure"/> says why.
    /// </summary>
    public IMessageLog Failed => _failed;

    internal WireTap WireTap { get; }

    /// <summary>Ends the logs. What they have recorded stays readable.</summary>
    public void Dispose()
    {
        _sent.Complete();
        _handled.Complete();
        _failed.Complete();
    }
}
