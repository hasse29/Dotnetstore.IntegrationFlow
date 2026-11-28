using Dotnetstore.IntegrationFlow.SqlServer;

namespace Dotnetstore.IntegrationFlow;

/// <summary>Adds SQL Server to an integration environment.</summary>
public static class SqlServerBuilderExtensions
{
    /// <summary>The name used when none is given.</summary>
    public const string DefaultSqlServerName = "sqlserver";

    /// <summary>Adds a SQL Server container named <see cref="DefaultSqlServerName"/>.</summary>
    /// <param name="builder">The environment builder.</param>
    /// <param name="configure">Must at least set <see cref="SqlServerOptions.AcceptEula"/>.</param>
    public static IIntegrationEnvironmentBuilder WithSqlServer(
        this IIntegrationEnvironmentBuilder builder,
        Action<SqlServerOptions> configure) =>
        builder.WithSqlServer(DefaultSqlServerName, configure);

    /// <summary>Adds a SQL Server container with the given resource name.</summary>
    /// <param name="builder">The environment builder.</param>
    /// <param name="name">The resource name.</param>
    /// <param name="configure">Must at least set <see cref="SqlServerOptions.AcceptEula"/>.</param>
    public static IIntegrationEnvironmentBuilder WithSqlServer(
        this IIntegrationEnvironmentBuilder builder,
        string name,
        Action<SqlServerOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new SqlServerOptions();
        configure(options);
        var settings = options.ToSettings();

        return builder.AddResource(name, context => new SqlServerResource(context, settings));
    }
}
