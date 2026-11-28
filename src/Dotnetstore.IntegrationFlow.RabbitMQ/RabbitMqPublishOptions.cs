namespace Dotnetstore.IntegrationFlow.RabbitMQ;

/// <summary>Settings for one published message.</summary>
public sealed class RabbitMqPublishOptions
{
    /// <summary>
    /// The exchange. When not set, the type's mapped exchange is used. An empty string is the
    /// default exchange, which routes to the queue named by <see cref="RoutingKey"/> and cannot be
    /// observed.
    /// </summary>
    public string? Exchange { get; set; }

    /// <summary>The routing key. When not set, the type's mapped routing key is used.</summary>
    public string? RoutingKey { get; set; }

    /// <summary>The message identifier. A new one is generated when not set.</summary>
    public string? MessageId { get; set; }

    /// <summary>The correlation identifier.</summary>
    public string? CorrelationId { get; set; }

    /// <summary>The causation identifier, sent in the <c>causation-id</c> header.</summary>
    public string? CausationId { get; set; }

    /// <summary>Additional headers.</summary>
    public IDictionary<string, object?> Headers { get; } = new Dictionary<string, object?>(StringComparer.Ordinal);

    /// <summary>
    /// Whether publishing fails when no queue is bound for the message. Default:
    /// <see langword="true"/>.
    /// </summary>
    public bool RequireRouting { get; set; } = true;
}
