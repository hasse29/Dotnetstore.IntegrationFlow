using System.Text;
using Dotnetstore.IntegrationFlow.Messaging;

namespace Dotnetstore.IntegrationFlow.Testing;

/// <summary>Describes observed messages in failure messages. Bodies are left out: they may be sensitive.</summary>
internal static class MessageDescription
{
    private const int Limit = 20;

    public static void Append(StringBuilder text, IReadOnlyList<ObservedMessage> messages)
    {
        text.AppendLine().Append("Observed ").Append(messages.Count).Append(messages.Count == 1 ? " message" : " messages");

        if (messages.Count == 0)
        {
            text.Append('.');
            return;
        }

        text.Append(':');

        foreach (var message in messages.Take(Limit))
        {
            text.AppendLine()
                .Append("- ")
                .Append(message.Payload?.GetType().Name ?? "(not deserialized)")
                .Append(" from '")
                .Append(message.Source)
                .Append("', routing key '")
                .Append(message.RoutingKey)
                .Append('\'');

            if (message.CorrelationId is not null)
            {
                text.Append(", correlation ID ").Append(message.CorrelationId);
            }

            if (message.PayloadError is not null)
            {
                text.Append(", error ").Append(message.PayloadError.GetType().Name);

                // Other messages, such as a serializer's, can quote the body.
                if (message.PayloadError is IntegrationFlowException)
                {
                    text.Append(": ").Append(message.PayloadError.Message);
                }
            }
        }

        if (messages.Count > Limit)
        {
            text.AppendLine().Append("... and ").Append(messages.Count - Limit).Append(" more.");
        }
    }
}
