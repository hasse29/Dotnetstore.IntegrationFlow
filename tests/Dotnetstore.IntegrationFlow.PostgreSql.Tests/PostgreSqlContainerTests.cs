using Dotnetstore.IntegrationFlow.Providers;
using Npgsql;

namespace Dotnetstore.IntegrationFlow.PostgreSql.Tests;

/// <summary>One server shared by the tests in <see cref="PostgreSqlContainerTests"/>.</summary>
public sealed class PostgreSqlFixture : IAsyncLifetime
{
    private IIntegrationEnvironment? _environment;

    public PostgreSqlResource Postgres => _environment!.GetResource<PostgreSqlResource>();

    public async ValueTask InitializeAsync() =>
        _environment = await IntegrationEnvironment.CreateBuilder()
            .WithPostgreSql(options =>
            {
                options.Database = "orders";
                options.Username = "tester";
                options.Password = "s3cret;with=separators";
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
public sealed class PostgreSqlContainerTests(PostgreSqlFixture fixture) : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private PostgreSqlResource Postgres => fixture.Postgres;

    // Every test starts from the same schema and data. Tests in one class do not run in parallel.
    public async ValueTask InitializeAsync() => await ExecuteAsync(
        """
        DROP SCHEMA IF EXISTS audit CASCADE;
        DROP SCHEMA public CASCADE;
        CREATE SCHEMA public;
        CREATE SCHEMA audit;
        CREATE TABLE orders (id serial PRIMARY KEY);
        CREATE TABLE order_lines (id serial PRIMARY KEY, order_id int NOT NULL REFERENCES orders (id));
        CREATE TABLE "MigrationHistory" (id text);
        CREATE TABLE audit.entries (id serial PRIMARY KEY);
        INSERT INTO orders DEFAULT VALUES;
        INSERT INTO order_lines (order_id) VALUES (1);
        INSERT INTO "MigrationHistory" VALUES ('initial');
        INSERT INTO audit.entries DEFAULT VALUES;
        """);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Uses_the_configured_database_and_credentials()
    {
        Assert.Equal(ResourceState.Running, Postgres.State);
        Assert.Equal("orders", await ScalarAsync<string>("SELECT current_database()"));
        Assert.Equal("tester", await ScalarAsync<string>("SELECT current_user::text"));
    }

    [Fact]
    public async Task Reset_deletes_all_rows_and_keeps_the_schema()
    {
        await Postgres.ResetAsync(Token);

        Assert.Equal((0, 0, 0, 0), await CountsAsync());
    }

    [Theory]
    [InlineData("MigrationHistory")]
    [InlineData("public.MigrationHistory")]
    public async Task Reset_keeps_excluded_tables(string table)
    {
        await Postgres.ResetAsync(options => options.ExcludedTables.Add(table), Token);

        Assert.Equal((0, 0, 1, 0), await CountsAsync());
    }

    [Fact]
    public async Task Reset_can_be_limited_to_schemas()
    {
        await Postgres.ResetAsync(options => options.IncludedSchemas.Add("audit"), Token);

        Assert.Equal((1, 1, 1, 0), await CountsAsync());
    }

    [Fact]
    public async Task Reset_can_skip_schemas()
    {
        await Postgres.ResetAsync(options => options.ExcludedSchemas.Add("audit"), Token);

        Assert.Equal((0, 0, 0, 1), await CountsAsync());
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public async Task Reset_restarts_sequences_only_when_asked(bool restart, int expectedId)
    {
        await Postgres.ResetAsync(options => options.RestartSequences = restart, Token);

        Assert.Equal(expectedId, await ScalarAsync<int>("INSERT INTO orders DEFAULT VALUES RETURNING id"));
    }

    [Fact]
    public async Task Reset_includes_tables_created_after_an_earlier_reset()
    {
        await Postgres.ResetAsync(Token);
        await ExecuteAsync("CREATE TABLE later (id int); INSERT INTO later VALUES (1);");

        await Postgres.ResetAsync(Token);

        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM later"));
    }

    [Fact]
    public async Task Reset_honors_cancellation()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Postgres.ResetAsync(new CancellationToken(canceled: true)));

        Assert.Equal((1, 1, 1, 1), await CountsAsync());
    }

    [Fact]
    public async Task Reset_keeps_the_migration_history_unless_told_otherwise()
    {
        await ExecuteAsync("""CREATE TABLE "__EFMigrationsHistory" (id text); INSERT INTO "__EFMigrationsHistory" VALUES ('initial');""");
        const string Count = "SELECT count(*) FROM \"__EFMigrationsHistory\"";

        await Postgres.ResetAsync(Token);

        Assert.Equal(1, await ScalarAsync<long>(Count));

        await Postgres.ResetAsync(options => options.ExcludedTables.Remove("__EFMigrationsHistory"), Token);

        Assert.Equal(0, await ScalarAsync<long>(Count));
    }

    [Fact]
    public async Task Databases_can_be_created_side_by_side_and_reset_separately()
    {
        // Names that have to be quoted and keep their case, and several creations at once.
        var databases = await Task.WhenAll(Enumerable.Range(1, 6)
            .Select(number => Postgres.CreateDatabaseAsync($"Per test\"{number}-{Guid.NewGuid():N}", Token)));

        foreach (var database in databases)
        {
            await ExecuteAsync("CREATE TABLE items (id int); INSERT INTO items VALUES (1);", database.ConnectionString);
        }

        await databases[0].ResetAsync(Token);

        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM items", databases[0].ConnectionString));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM items", databases[1].ConnectionString));
        Assert.Equal(databases[1].Name, await ScalarAsync<string>("SELECT current_database()::text", databases[1].ConnectionString));
        Assert.Equal((1, 1, 1, 1), await CountsAsync());
        await Assert.ThrowsAsync<PostgresException>(() => Postgres.CreateDatabaseAsync(databases[0].Name, Token));
        await Assert.ThrowsAsync<ArgumentException>(() => Postgres.CreateDatabaseAsync(new string('a', 64), Token));
    }

    [Fact]
    public async Task Reset_of_a_database_without_tables_fails()
    {
        await ExecuteAsync("DROP SCHEMA audit CASCADE; DROP SCHEMA public CASCADE; CREATE SCHEMA public;");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Postgres.ResetAsync(Token));
    }

    private async Task<(long Orders, long Lines, long History, long Audit)> CountsAsync() => (
        await ScalarAsync<long>("SELECT count(*) FROM orders"),
        await ScalarAsync<long>("SELECT count(*) FROM order_lines"),
        await ScalarAsync<long>("SELECT count(*) FROM \"MigrationHistory\""),
        await ScalarAsync<long>("SELECT count(*) FROM audit.entries"));

    private async Task ExecuteAsync(string sql, string? connectionString = null)
    {
        await using var connection = new NpgsqlConnection(connectionString ?? Postgres.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }

    private async Task<T> ScalarAsync<T>(string sql, string? connectionString = null)
    {
        await using var connection = new NpgsqlConnection(connectionString ?? Postgres.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(Token))!;
    }
}

[Trait("Category", "Docker")]
public class PostgreSqlLifecycleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stopping_removes_the_server()
    {
        await using var environment = await IntegrationEnvironment.CreateBuilder()
            .WithPostgreSql()
            .BuildAndStartAsync(Token);
        var postgres = environment.GetResource<PostgreSqlResource>();
        var connectionString = new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Pooling = false };

        await environment.StopAsync(Token);

        Assert.Equal(ResourceState.Stopped, postgres.State);
        Assert.Throws<InvalidOperationException>(() => postgres.ConnectionString);
        await using var connection = new NpgsqlConnection(connectionString.ConnectionString);
        await Assert.ThrowsAnyAsync<NpgsqlException>(() => connection.OpenAsync(Token));
    }

    [Fact]
    public async Task Unavailable_image_fails_startup_naming_the_resource()
    {
        var builder = IntegrationEnvironment.CreateBuilder()
            .WithPostgreSql("db", options => options.Image = "postgres:no-such-tag");

        var error = await Assert.ThrowsAsync<EnvironmentStartupException>(
            () => builder.BuildAndStartAsync(Token));

        Assert.Equal("db", Assert.Single(error.Failures).ResourceName);
        Assert.Empty(error.CleanupErrors);
    }
}
