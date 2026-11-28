using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow.SqlServer;

/// <summary>
/// Configures a SQL Server container. The values are read when the resource is registered; later
/// changes have no effect.
/// </summary>
/// <remarks>
/// The container runs the Developer edition, which Microsoft licenses for development and testing
/// only. The administrator is always <c>sa</c>.
/// </remarks>
public sealed class SqlServerOptions
{
    /// <summary>
    /// Set to <see langword="true"/> to accept Microsoft's SQL Server license terms, without which
    /// the server cannot be started. Default: <see langword="false"/>.
    /// </summary>
    public bool AcceptEula { get; set; }

    /// <summary>The container image.</summary>
    public string Image { get; set; } = "mcr.microsoft.com/mssql/server:2025-CU11-ubuntu-24.04";

    /// <summary>The database created at startup.</summary>
    public string Database { get; set; } = "integration";

    /// <summary>
    /// The password of <c>sa</c>. SQL Server requires at least 8 characters from three of: upper
    /// case, lower case, digits and symbols. The default is meant for disposable test containers only.
    /// </summary>
    public string Password { get; set; } = "Integration!Passw0rd";

    /// <summary>How readiness is polled after the container has started.</summary>
    public ReadinessOptions Readiness { get; set; } = ReadinessOptions.Default;

    internal SqlServerSettings ToSettings()
    {
        if (!AcceptEula)
        {
            throw new InvalidOperationException(
                "SQL Server requires you to accept Microsoft's license terms. Read them at " +
                "https://go.microsoft.com/fwlink/?linkid=857698 and set AcceptEula = true.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(Image);
        ArgumentException.ThrowIfNullOrWhiteSpace(Database);
        ArgumentException.ThrowIfNullOrWhiteSpace(Password);
        ArgumentNullException.ThrowIfNull(Readiness);

        // A weak password makes the server exit, which would only show up as a startup timeout.
        if (!IsStrongEnough(Password))
        {
            throw new ArgumentException(
                "SQL Server requires a password of at least 8 characters from three of: upper case, " +
                "lower case, digits and symbols.",
                nameof(Password));
        }

        return new SqlServerSettings(Image, Database, Password, Readiness);
    }

    private static bool IsStrongEnough(string password) =>
        password.Length >= 8 &&
        new[]
        {
            password.Any(char.IsUpper),
            password.Any(char.IsLower),
            password.Any(char.IsDigit),
            password.Any(character => !char.IsLetterOrDigit(character)),
        }.Count(present => present) >= 3;
}

internal sealed record SqlServerSettings(
    string Image,
    string Database,
    string Password,
    ReadinessOptions Readiness);
