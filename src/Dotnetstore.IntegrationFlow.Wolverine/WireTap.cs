using Dotnetstore.IntegrationFlow.Messaging;
using global::Wolverine;

namespace Dotnetstore.IntegrationFlow.Wolverine;

/// <summary>Turns what Wolverine reports to a wire tap into log entries.</summary>
internal sealed class WireTap(MessageLog sent, MessageLog handled, MessageLog failed) : IWireTap
{
    public ValueTask RecordSuccessAsync(Envelope envelope)
    {
        // Wolverine reports success both for a send and for a handled message. Only the latter has
        // been attempted.
        Record(envelope.Attempts == 0 ? sent : handled, envelope, failure: null);
        return ValueTask.CompletedTask;
    }

    public ValueTask RecordFailureAsync(Envelope envelope, Exception exception)
    {
        Record(failed, envelope, exception);
        return ValueTask.CompletedTask;
    }

    private static void Record(MessageLog log, Envelope envelope, Exception? failure)
    {
        var message = envelope.Message;

        // Wolverine's own traffic is not part of the application under test.
        if (message?.GetType().Assembly == typeof(IWireTap).Assembly)
        {
            return;
        }

        log.Add(new ObservedMessage
        {
            Source = envelope.Destination?.ToString() ?? string.Empty,
            RoutingKey = envelope.TopicName ?? string.Empty,
            Body = default,
            ReceivedAt = TimeProvider.System.GetUtcNow(),
            MessageId = envelope.Id.ToString(),
            CorrelationId = envelope.CorrelationId,
            Headers = envelope.HasHeaders
                ? envelope.Headers.ToDictionary(header => header.Key, header => (object?)header.Value, StringComparer.Ordinal)
                : new Dictionary<string, object?>(StringComparer.Ordinal),
            Payload = message,
            Failure = failure,
            PayloadError = message is null
                ? new IntegrationFlowException($"Wolverine gave no message object for '{envelope.MessageType}'.")
                : null,
        });
    }
}
