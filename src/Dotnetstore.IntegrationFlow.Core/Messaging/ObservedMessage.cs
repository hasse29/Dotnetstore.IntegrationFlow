namespace Dotnetstore.IntegrationFlow.Messaging;

/// <summary>
/// A message in an observation log. What its presence proves depends on the log: a broker observer
/// shows that the message was routed to it, not that an application consumed or processed it.
/// </summary>
public sealed record ObservedMessage
{
    /// <summary>Where the message was published, for example an exchange.</summary>
    public required string Source { get; init; }

    /// <summary>The routing key or subject.</summary>
    public required string RoutingKey { get; init; }

    /// <summary>The raw body.</summary>
    public required ReadOnlyMemory<byte> Body { get; init; }

    /// <summary>When the observer received the message.</summary>
    public required DateTimeOffset ReceivedAt { get; init; }

    /// <summary>The message identifier, if the publisher set one.</summary>
    public string? MessageId { get; init; }

    /// <summary>The correlation identifier, if the publisher set one.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>The identifier of the message that caused this one, if the publisher set one.</summary>
    public string? CausationId { get; init; }

    /// <summary>The message headers. Textual values are strings.</summary>
    public IReadOnlyDictionary<string, object?> Headers { get; init; } =
        new Dictionary<string, object?>(StringComparer.Ordinal);

    /// <summary>
    /// The deserialized body, or <see langword="null"/> if the observer expects no particular type
    /// here or the body could not be read.
    /// </summary>
    public object? Payload { get; init; }

    /// <summary>The consumer that handled the message, in logs that record consumption.</summary>
    public string? ConsumerName { get; init; }

    /// <summary>Why handling the message failed, in logs that record failures.</summary>
    public Exception? Failure { get; init; }

    /// <summary>
    /// Why <see cref="Payload"/> could not be produced, if that was attempted. Assertion failures
    /// print the message of an <see cref="IntegrationFlowException"/>, so it must not quote the body.
    /// </summary>
    public Exception? PayloadError { get; init; }
}
