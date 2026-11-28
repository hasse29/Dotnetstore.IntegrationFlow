namespace Dotnetstore.IntegrationFlow.RabbitMQ;

/// <summary>Chooses what an observer receives and how bodies are deserialized.</summary>
public sealed class RabbitMqObservationBuilder
{
    private readonly RabbitMqSettings _settings;

    internal RabbitMqObservationBuilder(RabbitMqSettings settings) => _settings = settings;

    internal List<ObserverBinding> Bindings { get; } = [];

    /// <summary>Observes the route mapped for <typeparamref name="T"/>.</summary>
    /// <exception cref="InvalidOperationException">The type has no mapping.</exception>
    public RabbitMqObservationBuilder Bind<T>()
    {
        var route = _settings.RouteFor(typeof(T));
        return Add(route.Exchange, route.RoutingKey, typeof(T));
    }

    /// <summary>
    /// Observes an exchange and routing key, reading bodies as <typeparamref name="T"/>. Topic
    /// wildcards work on topic exchanges.
    /// </summary>
    public RabbitMqObservationBuilder Bind<T>(string exchange, string routingKey) =>
        Add(exchange, routingKey, typeof(T));

    /// <summary>Observes an exchange and routing key without deserializing.</summary>
    public RabbitMqObservationBuilder Bind(string exchange, string routingKey) =>
        Add(exchange, routingKey, payloadType: null);

    private RabbitMqObservationBuilder Add(string exchange, string routingKey, Type? payloadType)
    {
        if (string.IsNullOrWhiteSpace(exchange))
        {
            throw new ArgumentException(
                "The default exchange cannot be observed. Publish through a named exchange.", nameof(exchange));
        }

        ArgumentNullException.ThrowIfNull(routingKey);
        Bindings.Add(new ObserverBinding(exchange, routingKey, payloadType));
        return this;
    }
}
