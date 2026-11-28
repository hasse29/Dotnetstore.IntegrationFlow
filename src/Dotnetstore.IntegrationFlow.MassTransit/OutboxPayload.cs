using System.Collections.Concurrent;
using System.Text.Json;
using MassTransit;
using MassTransit.Serialization;

namespace Dotnetstore.IntegrationFlow.MassTransit;

/// <summary>Reads the message back out of a stored envelope.</summary>
internal static class OutboxPayload
{
    private const string Prefix = "urn:message:";

    private static readonly ConcurrentDictionary<string, Type> Known = new(StringComparer.Ordinal);

    public static (object? Payload, Exception? Error) Read(
        ReadOnlyMemory<byte> body,
        System.Net.Mime.ContentType? contentType,
        string[]? messageTypes)
    {
        // These errors are printed by failing assertions, so they must not quote the body.
        if (contentType?.MediaType != "application/vnd.masstransit+json")
        {
            return Failed($"Only the default JSON envelope can be read, not '{contentType?.MediaType}'.");
        }

        var type = messageTypes?.Select(Find).FirstOrDefault(found => found is not null);

        if (type is null)
        {
            return Failed(
                $"No loaded type matches {string.Join(", ", messageTypes ?? [])}. " +
                "Generic messages and custom message URNs are not supported.");
        }

        try
        {
            using var envelope = JsonDocument.Parse(body);
            return (envelope.RootElement.GetProperty("message").Deserialize(type, SystemTextJsonMessageSerializer.Options), null);
        }
#pragma warning disable CA1031 // Recorded, not thrown: this runs inside the application's pipeline.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return (null, exception);
        }
    }

    private static (object?, Exception) Failed(string reason) => (null, new IntegrationFlowException(reason));

    // urn:message:Namespace:Name, or Namespace:Outer+Name for a nested type.
    private static Type? Find(string urn)
    {
        if (Known.TryGetValue(urn, out var known))
        {
            return known;
        }

        var separator = urn.LastIndexOf(':');

        if (!urn.StartsWith(Prefix, StringComparison.Ordinal) || separator < Prefix.Length)
        {
            return null;
        }

        var name = $"{urn[Prefix.Length..separator]}.{urn[(separator + 1)..]}";
        var type = AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name))
            .FirstOrDefault(candidate => candidate is not null && MessageUrn.ForTypeString(candidate) == urn);

        // Only hits are kept: an assembly that is loaded later may hold the type.
        return type is null ? null : Known.GetOrAdd(urn, type);
    }
}
