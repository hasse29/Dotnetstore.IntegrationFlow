using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow.PostgreSql;

/// <summary>
/// Configures a PostgreSQL container. The values are read when the resource is registered; later
/// changes have no effect.
/// </summary>
public sealed class PostgreSqlOptions
{
    /// <summary>The container image.</summary>
    public string Image { get; set; } = "postgres:18.7-alpine";

    /// <summary>The database created at startup.</summary>
    public string Database { get; set; } = "integration";

    /// <summary>The superuser name.</summary>
    public string Username { get; set; } = "postgres";

    /// <summary>
    /// The superuser password. The default is meant for disposable test containers only.
    /// </summary>
    public string Password { get; set; } = "postgres";

    /// <summary>How readiness is polled after the container has started.</summary>
    public ReadinessOptions Readiness { get; set; } = ReadinessOptions.Default;

    internal PostgreSqlSettings ToSettings()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Image);
        ArgumentException.ThrowIfNullOrWhiteSpace(Database);
        ArgumentException.ThrowIfNullOrWhiteSpace(Username);
        ArgumentException.ThrowIfNullOrWhiteSpace(Password);
        ArgumentNullException.ThrowIfNull(Readiness);

        return new PostgreSqlSettings(Image, Database, Username, Password, Readiness);
    }
}

internal sealed record PostgreSqlSettings(
    string Image,
    string Database,
    string Username,
    string Password,
    ReadinessOptions Readiness);
