using Dotnetstore.IntegrationFlow.RabbitMQ;

namespace Dotnetstore.IntegrationFlow;

/// <summary>Adds RabbitMQ to an integration environment.</summary>
public static class RabbitMqBuilderExtensions
{
    /// <summary>The name used when none is given.</summary>
    public const string DefaultRabbitMqName = "rabbitmq";

    /// <summary>Adds a RabbitMQ container named <see cref="DefaultRabbitMqName"/>.</summary>
    public static IIntegrationEnvironmentBuilder WithRabbitMq(
        this IIntegrationEnvironmentBuilder builder,
        Action<RabbitMqOptions>? configure = null) =>
        builder.WithRabbitMq(DefaultRabbitMqName, configure);

    /// <summary>Adds a RabbitMQ container with the given resource name.</summary>
    public static IIntegrationEnvironmentBuilder WithRabbitMq(
        this IIntegrationEnvironmentBuilder builder,
        string name,
        Action<RabbitMqOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = new RabbitMqOptions();
        configure?.Invoke(options);
        var settings = options.ToSettings();

        return builder.AddResource(name, context => new RabbitMqResource(context, settings));
    }
}
