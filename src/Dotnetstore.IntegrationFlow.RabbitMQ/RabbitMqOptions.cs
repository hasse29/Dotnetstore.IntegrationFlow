using System.Text.Json;
using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow.RabbitMQ;

/// <summary>
/// Configures a RabbitMQ container. The values are read when the resource is registered; later
/// changes have no effect.
/// </summary>
public sealed class RabbitMqOptions
{
    private const string DefaultImage = "rabbitmq:4.4.1-alpine";
    private const string DefaultManagementImage = "rabbitmq:4.4.1-management-alpine";

    private readonly Dictionary<Type, MessageRoute> _routes = [];

    /// <summary>
    /// The container image. When not set, a pinned official image is used, with or without the
    /// management plugin according to <see cref="EnableManagementPlugin"/>.
    /// </summary>
    public string? Image { get; set; }

    /// <summary>The user name.</summary>
    public string Username { get; set; } = "integration";

    /// <summary>The password. The default is meant for disposable test containers only.</summary>
    public string Password { get; set; } = "integration";

    /// <summary>The virtual host, created at startup.</summary>
    public string VirtualHost { get; set; } = "/";

    /// <summary>
    /// Exposes the management UI. A custom <see cref="Image"/> must then include the plugin.
    /// </summary>
    public bool EnableManagementPlugin { get; set; }

    /// <summary>
    /// How message bodies are serialized. Default: <see cref="JsonSerializerOptions.Web"/> with
    /// <see cref="JsonSerializerOptions.RespectRequiredConstructorParameters"/>, so that a body lacking
    /// a constructor parameter is reported instead of being read with a default value.
    /// </summary>
    public JsonSerializerOptions SerializerOptions { get; set; } =
        new(JsonSerializerOptions.Web) { RespectRequiredConstructorParameters = true };

    /// <summary>How readiness is polled after the container has started.</summary>
    public ReadinessOptions Readiness { get; set; } = ReadinessOptions.Default;

    /// <summary>
    /// States where messages of type <typeparamref name="T"/> are published, so that publishing and
    /// observing do not have to repeat it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The type is already mapped.</exception>
    public RabbitMqOptions Map<T>(string exchange, string routingKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exchange);
        ArgumentNullException.ThrowIfNull(routingKey);

        if (!_routes.TryAdd(typeof(T), new MessageRoute(exchange, routingKey)))
        {
            throw new InvalidOperationException($"{typeof(T).Name} is already mapped.");
        }

        return this;
    }

    internal RabbitMqSettings ToSettings()
    {
        if (Image is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(Image);
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(Username);
        ArgumentException.ThrowIfNullOrWhiteSpace(Password);
        ArgumentException.ThrowIfNullOrWhiteSpace(VirtualHost);
        ArgumentNullException.ThrowIfNull(SerializerOptions);
        ArgumentNullException.ThrowIfNull(Readiness);

        return new RabbitMqSettings(
            Image ?? (EnableManagementPlugin ? DefaultManagementImage : DefaultImage),
            Username,
            Password,
            VirtualHost,
            EnableManagementPlugin,
            SerializerOptions,
            Readiness,
            new Dictionary<Type, MessageRoute>(_routes));
    }
}

internal sealed record MessageRoute(string Exchange, string RoutingKey);

internal sealed record RabbitMqSettings(
    string Image,
    string Username,
    string Password,
    string VirtualHost,
    bool ManagementPlugin,
    JsonSerializerOptions SerializerOptions,
    ReadinessOptions Readiness,
    IReadOnlyDictionary<Type, MessageRoute> Routes)
{
    public MessageRoute RouteFor(Type type) =>
        Routes.TryGetValue(type, out var route)
            ? route
            : throw new InvalidOperationException(
                $"{type.Name} has no route. Add options.Map<{type.Name}>(exchange, routingKey) " +
                "or give the exchange and routing key explicitly.");
}
