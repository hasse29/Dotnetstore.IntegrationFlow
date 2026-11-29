namespace Dotnetstore.IntegrationFlow.RabbitMQ;

internal sealed record ObserverBinding(string Exchange, string RoutingKey, Type? PayloadType)
{
    /// <summary>Decides which type a delivered message has, from the bindings that can have delivered it.</summary>
    /// <param name="bindings">The bindings of the observer.</param>
    /// <param name="exchange">The exchange the message was published to.</param>
    /// <param name="routingKey">The routing key of the message.</param>
    /// <returns>
    /// The type, or none when the message is not to be deserialized, or a problem when it cannot be
    /// decided.
    /// </returns>
    public static (Type? Type, string? Problem) ResolvePayloadType(
        IReadOnlyList<ObserverBinding> bindings,
        string exchange,
        string routingKey)
    {
        bool KeyMatches(ObserverBinding binding) => TopicMatches(binding.RoutingKey, routingKey);

        // No binding names the exchange when the message came through an exchange-to-exchange binding.
        var scope = bindings.Where(binding => binding.Exchange == exchange).ToArray();

        if (scope.Length == 0)
        {
            scope = [.. bindings];
        }

        var candidates = scope.Where(KeyMatches).ToArray();

        // Fanout and headers exchanges deliver whatever the key is. A binding elsewhere that does
        // match the key may also be the one that delivered, through an exchange-to-exchange binding.
        if (candidates.Length == 0)
        {
            candidates = [.. scope, .. bindings.Except(scope).Where(KeyMatches)];
        }

        var types = candidates.Select(binding => binding.PayloadType).OfType<Type>().Distinct().ToArray();

        return types.Length switch
        {
            0 => (null, null),
            1 => (types[0], null),
            _ => (null,
                $"Cannot decide the message type for exchange '{exchange}' and routing key '{routingKey}'. " +
                "Use separate observers."),
        };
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
