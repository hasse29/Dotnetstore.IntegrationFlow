using System.Collections.Concurrent;
using System.Text;
using Dotnetstore.IntegrationFlow.Containers;
using Dotnetstore.IntegrationFlow.Providers;
using Microsoft.Extensions.Logging;
using Npgsql;
using Respawn;
using Respawn.Graph;
using Testcontainers.PostgreSql;

namespace Dotnetstore.IntegrationFlow.PostgreSql;

/// <summary>A PostgreSQL server running in a container that the environment owns.</summary>
public sealed partial class PostgreSqlResource : IIntegrationResource
{
    private readonly ResourceContext _context;
    private readonly PostgreSqlSettings _settings;
    private readonly ILogger _logger;

    private PostgreSqlContainer? _container;
    private string? _connectionString;

    // Remembered so that their pooled connections can be dropped with the server.
    private readonly ConcurrentBag<string> _databases = [];

    internal PostgreSqlResource(ResourceContext context, PostgreSqlSettings settings)
    {
        _context = context;
        _settings = settings;
        _logger = context.LoggerFactory.CreateLogger("Dotnetstore.IntegrationFlow.PostgreSql");
    }

    /// <inheritdoc />
    public string Name => _context.Name;

    /// <inheritdoc />
    public ResourceState State => _context.State;

    /// <summary>
    /// The connection string for the database. It contains the password, so do not log it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The resource is not running.</exception>
    public string ConnectionString =>
        State == ResourceState.Running && _connectionString is { } connectionString
            ? connectionString
            : throw new InvalidOperationException(
                $"PostgreSQL resource '{Name}' is {State}. The connection string is available while it is Running.");

    IReadOnlyCollection<string> IIntegrationResource.Dependencies => [];

    ReadinessOptions IIntegrationResource.Readiness => _settings.Readiness;

    /// <summary>
    /// Deletes the rows of every table in every user schema, except Entity Framework's migration
    /// history. The schema itself is kept.
    /// </summary>
    /// <inheritdoc cref="ResetAsync(Action{PostgreSqlResetOptions}, CancellationToken)" />
    public Task ResetAsync(CancellationToken cancellationToken = default) =>
        ResetCoreAsync(database: null, new PostgreSqlResetOptions(), cancellationToken);

    /// <summary>Deletes rows as selected by <paramref name="configure"/>, in one transaction.</summary>
    /// <remarks>
    /// Do not run this while other tests or the application under test are writing to the database.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The resource is not running, or no table matches the options. The latter usually means that
    /// migrations have not been applied yet.
    /// </exception>
    public Task ResetAsync(
        Action<PostgreSqlResetOptions> configure,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var options = new PostgreSqlResetOptions();
        configure(options);
        return ResetCoreAsync(database: null, options, cancellationToken);
    }

    /// <summary>
    /// Creates another, empty database on the same server, for example one per test.
    /// </summary>
    /// <remarks>It exists until the server is stopped.</remarks>
    /// <exception cref="InvalidOperationException">The resource is not running.</exception>
    public async Task<PostgreSqlDatabase> CreateDatabaseAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // The server would shorten a longer name, and the connection string would not match it.
        if (Encoding.UTF8.GetByteCount(name) > 63)
        {
            throw new ArgumentException("A PostgreSQL database name can be at most 63 bytes.", nameof(name));
        }

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        using var quoting = new NpgsqlCommandBuilder();
        await using var command = new NpgsqlCommand($"CREATE DATABASE {quoting.QuoteIdentifier(name)}", connection);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        _databases.Add(name);
        LogDatabaseCreated(_logger, name, Name);
        return new PostgreSqlDatabase(this, name);
    }

    internal string ConnectionStringFor(string database) =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = database }.ConnectionString;

    async Task IIntegrationResource.StartAsync(CancellationToken cancellationToken)
    {
        // Assigned before starting so that StopAsync can remove a partially started container.
        _container = new PostgreSqlBuilder(_settings.Image)
            .WithDatabase(_settings.Database)
            .WithUsername(_settings.Username)
            .WithPassword(_settings.Password)
            .WithLogger(_logger)
            .Build();

        await ResourceReaperGuard.EnsureStartedAsync(_logger, cancellationToken).ConfigureAwait(false);
        await _container.StartAsync(cancellationToken).ConfigureAwait(false);

        // Not _container.GetConnectionString(): it does not quote values, so a password containing
        // ';' would produce an invalid string.
        _connectionString = new NpgsqlConnectionStringBuilder
        {
            Host = _container.Hostname,
            Port = _container.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort),
            Database = _settings.Database,
            Username = _settings.Username,
            Password = _settings.Password,
        }.ConnectionString;
    }

    async Task<ReadinessResult> IIntegrationResource.CheckReadinessAsync(CancellationToken cancellationToken)
    {
        // Pooling is off so that every probe makes a real connection.
        var builder = new NpgsqlConnectionStringBuilder(_connectionString) { Pooling = false };

        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = new NpgsqlCommand("SELECT 1", connection);
        await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);

        return ReadinessResult.Ready;
    }

    async Task IIntegrationResource.StopAsync(CancellationToken cancellationToken)
    {
        if (_container is null)
        {
            return;
        }

        if (_connectionString is not null)
        {
            // Drop pooled connections to a server that is about to disappear.
            var databases = new NpgsqlConnectionStringBuilder(_connectionString);

            foreach (var connectionString in _databases
                .Select(database => new NpgsqlConnectionStringBuilder(databases.ConnectionString) { Database = database }.ConnectionString)
                .Append(_connectionString))
            {
                await using var connection = new NpgsqlConnection(connectionString);
                NpgsqlConnection.ClearPool(connection);
            }
        }

        await _container.DisposeAsync().ConfigureAwait(false);
        _container = null;
        _connectionString = null;
    }

    private static Table ToTable(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var separator = name.IndexOf('.', StringComparison.Ordinal);

        return separator < 0
            ? new Table(name)
            : new Table(name[..separator], name[(separator + 1)..]);
    }

    internal async Task ResetCoreAsync(
        string? database,
        PostgreSqlResetOptions options,
        CancellationToken cancellationToken)
    {
        var connectionString = database is null ? ConnectionString : ConnectionStringFor(database);
        cancellationToken.ThrowIfCancellationRequested();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        // Built for every reset, so that tables added since the last one are included.
        // Respawn takes no token here; WaitAsync lets the caller stop waiting.
        var respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            TablesToIgnore = [.. options.ExcludedTables.Select(ToTable)],
            SchemasToInclude = [.. options.IncludedSchemas],
            SchemasToExclude = [.. options.ExcludedSchemas],
            WithReseed = options.RestartSequences,
        }).WaitAsync(cancellationToken).ConfigureAwait(false);

        // Respawn's own ResetAsync cannot be cancelled, so its SQL is executed here.
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        foreach (var sql in new[] { respawner.DeleteSql, respawner.ReseedSql })
        {
            if (string.IsNullOrWhiteSpace(sql))
            {
                continue;
            }

            await using var command = new NpgsqlCommand(sql, connection, transaction);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        LogReset(_logger, database ?? _settings.Database, Name);
    }

    [LoggerMessage(1, LogLevel.Information, "Reset the data in database {Database} of PostgreSQL resource {Resource}")]
    private static partial void LogReset(ILogger logger, string database, string resource);

    [LoggerMessage(2, LogLevel.Information, "Created database {Database} in PostgreSQL resource {Resource}")]
    private static partial void LogDatabaseCreated(ILogger logger, string database, string resource);
}
