namespace Dotnetstore.IntegrationFlow.SqlServer.Tests;

/// <summary>Behavior that needs no Docker.</summary>
public class SqlServerConfigurationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_license_must_be_accepted()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => IntegrationEnvironment.CreateBuilder().WithSqlServer(_ => { }));

        Assert.Contains("AcceptEula", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Short1!")]
    [InlineData("alllowercase")]
    [InlineData("lowercase123")]
    public void A_password_the_server_would_refuse_is_rejected_at_registration(string password) =>
        Assert.Throws<ArgumentException>(() => IntegrationEnvironment.CreateBuilder().WithSqlServer(options =>
        {
            options.AcceptEula = true;
            options.Password = password;
        }));

    [Fact]
    public async Task Nothing_is_usable_before_the_resource_runs()
    {
        await using var environment = await IntegrationEnvironment.CreateBuilder()
            .WithSqlServer(options => options.AcceptEula = true)
            .BuildAsync(Token);
        var server = environment.GetResource<SqlServerResource>();

        Assert.Equal("sqlserver", server.Name);
        var error = Assert.Throws<InvalidOperationException>(() => server.ConnectionString);
        Assert.StartsWith("SQL Server resource 'sqlserver'", error.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => server.ResetAsync(Token));
    }
}
