namespace Dotnetstore.IntegrationFlow.SqlServer;

/// <summary>A database created with <see cref="SqlServerResource.CreateDatabaseAsync"/>.</summary>
public sealed class SqlServerDatabase
{
    private readonly SqlServerResource _server;

    internal SqlServerDatabase(SqlServerResource server, string name)
    {
        _server = server;
        Name = name;
    }

    /// <summary>The name of the database.</summary>
    public string Name { get; }

    /// <summary>
    /// The connection string for this database. It contains the password, so do not log it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The server is not running.</exception>
    public string ConnectionString => _server.ConnectionStringFor(Name);

    /// <summary>
    /// Deletes the rows of every table in every user schema of this database, except Entity
    /// Framework's migration history.
    /// </summary>
    public Task ResetAsync(CancellationToken cancellationToken = default) =>
        _server.ResetCoreAsync(Name, new SqlServerResetOptions(), cancellationToken);

    /// <summary>Deletes rows of this database as selected by <paramref name="configure"/>.</summary>
    /// <inheritdoc cref="SqlServerResource.ResetAsync(Action{SqlServerResetOptions}, CancellationToken)" path="/exception"/>
    public Task ResetAsync(Action<SqlServerResetOptions> configure, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var options = new SqlServerResetOptions();
        configure(options);
        return _server.ResetCoreAsync(Name, options, cancellationToken);
    }
}
