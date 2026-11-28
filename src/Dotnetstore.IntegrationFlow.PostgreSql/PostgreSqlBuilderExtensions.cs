using Dotnetstore.IntegrationFlow.PostgreSql;

namespace Dotnetstore.IntegrationFlow;

/// <summary>Adds PostgreSQL to an integration environment.</summary>
public static class PostgreSqlBuilderExtensions
{
    /// <summary>The name used when none is given.</summary>
    public const string DefaultPostgreSqlName = "postgresql";

    /// <summary>Adds a PostgreSQL container named <see cref="DefaultPostgreSqlName"/>.</summary>
    public static IIntegrationEnvironmentBuilder WithPostgreSql(
        this IIntegrationEnvironmentBuilder builder,
        Action<PostgreSqlOptions>? configure = null) =>
        builder.WithPostgreSql(DefaultPostgreSqlName, configure);

    /// <summary>Adds a PostgreSQL container with the given resource name.</summary>
    public static IIntegrationEnvironmentBuilder WithPostgreSql(
        this IIntegrationEnvironmentBuilder builder,
        string name,
        Action<PostgreSqlOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = new PostgreSqlOptions();
        configure?.Invoke(options);
        var settings = options.ToSettings();

        return builder.AddResource(name, context => new PostgreSqlResource(context, settings));
    }
}
