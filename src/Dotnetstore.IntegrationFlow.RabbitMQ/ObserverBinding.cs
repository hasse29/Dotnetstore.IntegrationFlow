namespace Dotnetstore.IntegrationFlow.RabbitMQ;

internal sealed record ObserverBinding(string Exchange, string RoutingKey, Type? PayloadType)
{
    /// <summary>
    /// Decides which type a delivery should be read as. The exchange alone decides when only one
    /// type is bound to it, whatever the exchange type; otherwise routing keys are matched as topic
    /// patterns.
    /// </summary>
    public static (Type? Type, string? Problem) ResolvePayloadType(
        IReadOnlyList<ObserverBinding> bindings,
        string exchange,
        string routingKey)
    {
        var candidates = bindings
            .Where(binding => binding.Exchange == exchange && binding.PayloadType is not null)
            .ToArray();

        var types = candidates.Select(binding => binding.PayloadType!).Distinct().ToArray();

        if (types.Length > 1)
        {
            types = candidates
                .Where(binding => TopicMatches(binding.RoutingKey, routingKey))
                .Select(binding => binding.PayloadType!)
                .Distinct()
                .ToArray();

            if (types.Length != 1)
            {
                return (null,
                    $"Cannot decide the message type for exchange '{exchange}' and routing key '{routingKey}'. " +
                    "Use separate observers.");
            }
        }

        return (types.Length == 1 ? types[0] : null, null);
    }

    // AMQP topic matching: '*' is exactly one word and '#' is zero or more words.
    internal static bool TopicMatches(string pattern, string routingKey)
    {
        return Matches(pattern.Split('.'), 0, routingKey.Split('.'), 0);

        static bool Matches(string[] pattern, int p, string[] key, int k)
        {
            if (p == pattern.Length)
            {
                return k == key.Length;
            }

            if (pattern[p] == "#")
            {
                return Matches(pattern, p + 1, key, k) || (k < key.Length && Matches(pattern, p, key, k + 1));
            }

            return k < key.Length
                && (pattern[p] == "*" || pattern[p] == key[k])
                && Matches(pattern, p + 1, key, k + 1);
        }
    }
}
