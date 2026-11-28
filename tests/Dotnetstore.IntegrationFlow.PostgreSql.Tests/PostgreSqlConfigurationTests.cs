namespace Dotnetstore.IntegrationFlow.PostgreSql.Tests;

/// <summary>Behavior that needs no Docker.</summary>
public class PostgreSqlConfigurationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Resource_has_a_default_name_and_does_no_io_when_built()
    {
        await using var environment = await IntegrationEnvironment.CreateBuilder()
            .WithPostgreSql()
            .WithPostgreSql("reporting")
            .BuildAsync(Token);

        Assert.Equal(ResourceState.Created, environment.GetResource<PostgreSqlResource>("postgresql").State);
        Assert.Equal("reporting", environment.GetResource<PostgreSqlResource>("reporting").Name);
    }

    [Fact]
    public async Task Connection_string_and_reset_require_a_running_resource()
    {
        await using var environment = await IntegrationEnvironment.CreateBuilder()
            .WithPostgreSql()
            .BuildAsync(Token);
        var postgres = environment.GetResource<PostgreSqlResource>();

        Assert.Throws<InvalidOperationException>(() => postgres.ConnectionString);
        await Assert.ThrowsAsync<InvalidOperationException>(() => postgres.ResetAsync(Token));
    }

    [Theory]
    [InlineData("image")]
    [InlineData("database")]
    [InlineData("username")]
    [InlineData("password")]
    public void Blank_options_are_rejected_at_registration(string option) =>
        Assert.Throws<ArgumentException>(() => IntegrationEnvironment.CreateBuilder().WithPostgreSql(options =>
        {
            switch (option)
            {
                case "image": options.Image = " "; break;
                case "database": options.Database = " "; break;
                case "username": options.Username = " "; break;
                default: options.Password = " "; break;
            }
        }));
}
