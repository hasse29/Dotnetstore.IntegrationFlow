using Microsoft.Data.SqlClient;

namespace Dotnetstore.IntegrationFlow.SqlServer.Tests;

/// <summary>One server shared by the tests. Each test builds the tables it needs.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    // Characters that must be quoted in a connection string.
    public const string Password = "p@ss;W0rd=with'quotes";

    private IIntegrationEnvironment? _environment;

    public SqlServerResource Server => _environment!.GetResource<SqlServerResource>();

    public async ValueTask InitializeAsync() =>
        _environment = await IntegrationEnvironment.CreateBuilder()

            // The first run pulls a large image.
            .WithTimeout(TimeSpan.FromMinutes(10))
            .WithSqlServer(options =>
            {
                options.AcceptEula = true;
                options.Database = "orders-test";
                options.Password = Password;
            })
            .BuildAndStartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (_environment is not null)
        {
            await _environment.DisposeAsync();
        }
    }
}

[Trait("Category", "Docker")]
public sealed class SqlServerTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>, IAsyncLifetime
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private SqlServerResource Server => fixture.Server;

    // Every test starts from the same empty schema.
    public async ValueTask InitializeAsync()
    {
        await ExecuteAsync(
            """
            IF OBJECT_ID('audit.Prices') IS NOT NULL
                ALTER TABLE audit.Prices SET (SYSTEM_VERSIONING = OFF);
            IF OBJECT_ID('dbo.FK_Teams_Captain') IS NOT NULL
                ALTER TABLE dbo.Teams DROP CONSTRAINT FK_Teams_Captain;
            DROP TABLE IF EXISTS dbo.Players, dbo.Teams, audit.Prices, audit.PricesHistory, audit.Entries, dbo.Lines, dbo.Orders, dbo.Countries;
            """);
        await ExecuteAsync("IF SCHEMA_ID('audit') IS NULL EXEC('CREATE SCHEMA audit')");
        await ExecuteAsync(
            """
            CREATE TABLE dbo.Orders (Id int IDENTITY PRIMARY KEY, Item nvarchar(50) NOT NULL);
            CREATE TABLE dbo.Lines (Id int IDENTITY PRIMARY KEY, OrderId int NOT NULL REFERENCES dbo.Orders (Id));
            CREATE TABLE dbo.Countries (Code char(2) PRIMARY KEY);
            CREATE TABLE audit.Entries (Id int IDENTITY PRIMARY KEY);
            INSERT dbo.Orders (Item) VALUES (N'keyboard');
            INSERT dbo.Lines (OrderId) VALUES (1);
            INSERT dbo.Countries VALUES ('SE');
            INSERT audit.Entries DEFAULT VALUES;
            """);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_connection_string_reaches_the_configured_database()
    {
        Assert.Equal("orders-test", await ScalarAsync("SELECT DB_NAME()"));
        Assert.Equal(SqlServerFixture.Password, new SqlConnectionStringBuilder(Server.ConnectionString).Password);
    }

    [Fact]
    public async Task Reset_deletes_rows_in_every_schema_and_keeps_identities()
    {
        await Server.ResetAsync(Token);

        Assert.Equal(0, await CountAsync("dbo.Orders"));
        Assert.Equal(0, await CountAsync("dbo.Lines"));
        Assert.Equal(0, await CountAsync("dbo.Countries"));
        Assert.Equal(0, await CountAsync("audit.Entries"));
        await ExecuteAsync("INSERT dbo.Orders (Item) VALUES (N'mouse')");
        Assert.Equal(2, await ScalarAsync("SELECT Id FROM dbo.Orders"));
    }

    [Fact]
    public async Task Reset_can_keep_tables_and_schemas_and_restart_identities()
    {
        await Server.ResetAsync(
            options =>
            {
                options.ExcludedTables.Add("dbo.Countries");
                options.ExcludedSchemas.Add("audit");
                options.RestartIdentities = true;
            },
            Token);

        Assert.Equal(0, await CountAsync("dbo.Orders"));
        Assert.Equal(1, await CountAsync("dbo.Countries"));
        Assert.Equal(1, await CountAsync("audit.Entries"));
        await ExecuteAsync("INSERT dbo.Orders (Item) VALUES (N'mouse')");
        Assert.Equal(1, await ScalarAsync("SELECT Id FROM dbo.Orders"));
    }

    [Fact]
    public async Task Reset_can_be_limited_to_a_schema()
    {
        await Server.ResetAsync(options => options.IncludedSchemas.Add("audit"), Token);

        Assert.Equal(0, await CountAsync("audit.Entries"));
        Assert.Equal(1, await CountAsync("dbo.Orders"));
    }

    [Fact]
    public async Task Reset_empties_a_temporal_table_and_leaves_its_history()
    {
        await ExecuteAsync(
            """
            CREATE TABLE audit.Prices (
                Id int PRIMARY KEY,
                Amount int NOT NULL,
                ValidFrom datetime2 GENERATED ALWAYS AS ROW START NOT NULL,
                ValidTo datetime2 GENERATED ALWAYS AS ROW END NOT NULL,
                PERIOD FOR SYSTEM_TIME (ValidFrom, ValidTo))
            WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = audit.PricesHistory));
            """);
        await ExecuteAsync("INSERT audit.Prices (Id, Amount) VALUES (1, 10); UPDATE audit.Prices SET Amount = 20;");

        await Server.ResetAsync(Token);

        Assert.Equal(0, await CountAsync("audit.Prices"));
        Assert.NotEqual(0, await CountAsync("audit.PricesHistory"));
    }

    [Fact]
    public async Task Reset_handles_tables_that_reference_each_other()
    {
        await ExecuteAsync(
            """
            CREATE TABLE dbo.Teams (Id int PRIMARY KEY, CaptainId int NULL);
            CREATE TABLE dbo.Players (Id int PRIMARY KEY, TeamId int NOT NULL REFERENCES dbo.Teams (Id));
            ALTER TABLE dbo.Teams ADD CONSTRAINT FK_Teams_Captain FOREIGN KEY (CaptainId) REFERENCES dbo.Players (Id);
            INSERT dbo.Teams (Id) VALUES (1);
            INSERT dbo.Players VALUES (1, 1);
            UPDATE dbo.Teams SET CaptainId = 1;
            """);

        await Server.ResetAsync(Token);

        Assert.Equal(0, await CountAsync("dbo.Teams"));
        Assert.Equal(0, await CountAsync("dbo.Players"));

        // The constraints are enforced again, and trusted.
        Assert.Equal(0, await ScalarAsync(
            "SELECT COUNT(*) FROM sys.foreign_keys WHERE is_disabled = 1 OR is_not_trusted = 1"));
        await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync("INSERT dbo.Players VALUES (2, 99)"));
    }

    [Fact]
    public async Task Reset_keeps_the_migration_history_unless_told_otherwise()
    {
        await ExecuteAsync(
            """
            DROP TABLE IF EXISTS dbo.__EFMigrationsHistory;
            CREATE TABLE dbo.__EFMigrationsHistory (MigrationId nvarchar(150) PRIMARY KEY);
            INSERT dbo.__EFMigrationsHistory VALUES (N'initial');
            """);

        await Server.ResetAsync(Token);

        Assert.Equal(1, await CountAsync("dbo.__EFMigrationsHistory"));
        Assert.Equal(0, await CountAsync("dbo.Orders"));

        await Server.ResetAsync(options => options.ExcludedTables.Remove("__EFMigrationsHistory"), Token);

        Assert.Equal(0, await CountAsync("dbo.__EFMigrationsHistory"));
        await ExecuteAsync("DROP TABLE dbo.__EFMigrationsHistory");
    }

    [Fact]
    public async Task Databases_can_be_created_side_by_side_and_reset_separately()
    {
        // Names that have to be quoted, and several creations at once.
        var databases = await Task.WhenAll(Enumerable.Range(1, 6)
            .Select(number => Server.CreateDatabaseAsync($"per test]{number}-{Guid.NewGuid():N}", Token)));

        foreach (var database in databases)
        {
            await ExecuteAsync("CREATE TABLE dbo.Items (Id int PRIMARY KEY); INSERT dbo.Items VALUES (1);", database.ConnectionString);
        }

        await databases[0].ResetAsync(Token);

        Assert.Equal(0, await ScalarAsync("SELECT COUNT(*) FROM dbo.Items", databases[0].ConnectionString));
        Assert.Equal(1, await ScalarAsync("SELECT COUNT(*) FROM dbo.Items", databases[1].ConnectionString));
        Assert.Equal(databases[1].Name, await ScalarAsync("SELECT DB_NAME()", databases[1].ConnectionString));
        Assert.Equal(1, await CountAsync("dbo.Orders"));
        await Assert.ThrowsAsync<SqlException>(() => Server.CreateDatabaseAsync(databases[0].Name, Token));
    }

    [Fact]
    public async Task A_cancelled_reset_changes_nothing()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Server.ResetAsync(cancelled.Token));

        Assert.Equal(1, await CountAsync("dbo.Orders"));
    }

    private async Task<int> CountAsync(string table) => (int)(await ScalarAsync($"SELECT COUNT(*) FROM {table}"))!;

    private async Task ExecuteAsync(string sql, string? connectionString = null) => await ScalarAsync(sql, connectionString);

    private async Task<object?> ScalarAsync(string sql, string? connectionString = null)
    {
        await using var connection = new SqlConnection(connectionString ?? Server.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new SqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(Token);
    }
}
