namespace Dotnetstore.IntegrationFlow.PostgreSql;

/// <summary>A database created with <see cref="PostgreSqlResource.CreateDatabaseAsync"/>.</summary>
public sealed class PostgreSqlDatabase
{
    private readonly PostgreSqlResource _server;

    internal PostgreSqlDatabase(PostgreSqlResource server, string name)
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
        _server.ResetCoreAsync(Name, new PostgreSqlResetOptions(), cancellationToken);

    /// <summary>Deletes rows of this database as selected by <paramref name="configure"/>.</summary>
    /// <inheritdoc cref="PostgreSqlResource.ResetAsync(Action{PostgreSqlResetOptions}, CancellationToken)" path="/exception"/>
    public Task ResetAsync(Action<PostgreSqlResetOptions> configure, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var options = new PostgreSqlResetOptions();
        configure(options);
        return _server.ResetCoreAsync(Name, options, cancellationToken);
    }
}
