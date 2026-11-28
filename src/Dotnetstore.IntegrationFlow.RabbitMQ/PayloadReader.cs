using System.Text.Json;

namespace Dotnetstore.IntegrationFlow.RabbitMQ;

/// <summary>Turns a body into the bound type, or says why it is not one.</summary>
internal static class PayloadReader
{
    private const string MassTransitContentType = "application/vnd.masstransit";

    public static (object? Payload, Exception? Error) Read(
        ReadOnlySpan<byte> body,
        Type type,
        string? contentType,
        JsonSerializerOptions options)
    {
        // The envelope is valid JSON, so reading it as the message could succeed with an empty object.
        if (contentType?.StartsWith(MassTransitContentType, StringComparison.OrdinalIgnoreCase) == true)
        {
            // Assertion failures print this message, so it must not quote the body.
            return (null, new RabbitMqMessagingException(
                "This is a MassTransit envelope, which this observer does not read. " +
                "Observe the bus with Dotnetstore.IntegrationFlow.MassTransit."));
        }

        try
        {
            var payload = JsonSerializer.Deserialize(body, type, options);
            return payload is null
                ? (null, new JsonException($"The body is null, not a {type.Name}."))
                : (payload, null);
        }
#pragma warning disable CA1031 // Recorded, not thrown: one bad message must not end the observation.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return (null, exception);
        }
    }
}
