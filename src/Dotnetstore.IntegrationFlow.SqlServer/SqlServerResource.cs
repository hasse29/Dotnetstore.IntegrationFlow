using Dotnetstore.IntegrationFlow.Containers;
using Dotnetstore.IntegrationFlow.Providers;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Respawn;
using Respawn.Graph;
using Testcontainers.MsSql;

namespace Dotnetstore.IntegrationFlow.SqlServer;

/// <summary>A PostgreSQL server running in a container that the environment owns.</summary>
public sealed partial class SqlServerResource : IIntegrationResource
{
    private readonly ResourceContext _context;
    private readonly SqlServerSettings _settings;
    private readonly ILogger _logger;

    private MsSqlContainer? _container;
    private string? _connectionString;

    internal SqlServerResource(ResourceContext context, SqlServerSettings settings)
    {
        _context = context;
        _settings = settings;
        _logger = context.LoggerFactory.CreateLogger("Dotnetstore.IntegrationFlow.SqlServer");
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

    /// <summary>Deletes the rows of every table in every user schema. The schema itself is kept.</summary>
    /// <inheritdoc cref="ResetAsync(Action{SqlServerResetOptions}, CancellationToken)" />
    public Task ResetAsync(CancellationToken cancellationToken = default) =>
        ResetCoreAsync(new SqlServerResetOptions(), cancellationToken);

    /// <summary>Deletes rows as selected by <paramref name="configure"/>, in one transaction.</summary>
    /// <remarks>
    /// Do not run this while other tests or the application under test are writing to the database.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The resource is not running, or no table matches the options. The latter usually means that
    /// migrations have not been applied yet.
    /// </exception>
    public Task ResetAsync(
        Action<SqlServerResetOptions> configure,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var options = new SqlServerResetOptions();
        configure(options);
        return ResetCoreAsync(options, cancellationToken);
    }

    async Task IIntegrationResource.StartAsync(CancellationToken cancellationToken)
    {
        // Assigned before starting so that StopAsync can remove a partially started container.
        // The module accepts the license; registration has already required the caller to.
        _container = new MsSqlBuilder(_settings.Image)
            .WithDatabase(_settings.Database)
            .WithPassword(_settings.Password)
            .WithLogger(_logger)
            .Build();

        await ResourceReaperGuard.EnsureStartedAsync(_logger, cancellationToken).ConfigureAwait(false);
        await _container.StartAsync(cancellationToken).ConfigureAwait(false);

        // Not _container.GetConnectionString(): it does not quote values, so a password containing
        // ';' would produce an invalid string.
        _connectionString = new SqlConnectionStringBuilder
        {
            DataSource = $"{_container.Hostname},{_container.GetMappedPublicPort(MsSqlBuilder.MsSqlPort)}",
            InitialCatalog = _settings.Database,
            UserID = "sa",
            Password = _settings.Password,

            // The container's certificate is self-signed.
            TrustServerCertificate = true,
        }.ConnectionString;
    }

    async Task<ReadinessResult> IIntegrationResource.CheckReadinessAsync(CancellationToken cancellationToken)
    {
        // Pooling is off so that every probe makes a real connection.
        var builder = new SqlConnectionStringBuilder(_connectionString) { Pooling = false };

        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = new SqlCommand("SELECT 1", connection);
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
            await using var connection = new SqlConnection(_connectionString);
            SqlConnection.ClearPool(connection);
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

    // Rows cannot be deleted from the history of a temporal table, so it is left alone.
    private static async Task<List<Table>> HistoryTablesAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(
            "SELECT SCHEMA_NAME(schema_id), name FROM sys.tables WHERE temporal_type = 1", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var tables = new List<Table>();

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            tables.Add(new Table(reader.GetString(0), reader.GetString(1)));
        }

        return tables;
    }

    private async Task ResetCoreAsync(SqlServerResetOptions options, CancellationToken cancellationToken)
    {
        var connectionString = ConnectionString;
        cancellationToken.ThrowIfCancellationRequested();

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var history = await HistoryTablesAsync(connection, cancellationToken).ConfigureAwait(false);

        // Built for every reset, so that tables added since the last one are included.
        // Respawn takes no token here; WaitAsync lets the caller stop waiting.
        var respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            TablesToIgnore = [.. options.ExcludedTables.Select(ToTable), .. history],
            SchemasToInclude = [.. options.IncludedSchemas],
            SchemasToExclude = [.. options.ExcludedSchemas],
            WithReseed = options.RestartIdentities,
        }).WaitAsync(cancellationToken).ConfigureAwait(false);

        // Respawn's own ResetAsync cannot be cancelled, so its SQL is executed here.
        await using var transaction = (SqlTransaction)await connection
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var sql in new[] { respawner.DeleteSql, respawner.ReseedSql })
        {
            if (string.IsNullOrWhiteSpace(sql))
            {
                continue;
            }

            await using var command = new SqlCommand(sql, connection, transaction);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        LogReset(_logger, Name);
    }

    [LoggerMessage(1, LogLevel.Information, "Reset the data in PostgreSQL resource {Resource}")]
    private static partial void LogReset(ILogger logger, string resource);
}
