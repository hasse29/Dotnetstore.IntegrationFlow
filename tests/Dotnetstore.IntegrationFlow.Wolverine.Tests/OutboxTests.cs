using Dotnetstore.IntegrationFlow.PostgreSql;
using Dotnetstore.IntegrationFlow.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using global::Wolverine;
using global::Wolverine.EntityFrameworkCore;
using global::Wolverine.Postgresql;

namespace Dotnetstore.IntegrationFlow.Wolverine.Tests;

public sealed class OrderRow
{
    public int Id { get; set; }
}

public sealed class OrderContext(DbContextOptions<OrderContext> options) : DbContext(options)
{
    public DbSet<OrderRow> Orders => Set<OrderRow>();
}

/// <summary>Durable local queues and the Entity Framework outbox, stored in PostgreSQL.</summary>
[Trait("Category", "Docker")]
public sealed class OutboxTests
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_outbox_message_is_sent_only_when_the_outbox_releases_it()
    {
        await using var environment = await IntegrationEnvironment.CreateBuilder()
            .WithPostgreSql()
            .BuildAndStartAsync(Token);
        var connectionString = environment.GetResource<PostgreSqlResource>().ConnectionString;
        using var observer = new WolverineObserver();

        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddDbContext<OrderContext>(
            options => options.UseNpgsql(connectionString), optionsLifetime: ServiceLifetime.Singleton);
        builder.UseWolverine(options =>
        {
            options.ApplicationAssembly = typeof(OutboxTests).Assembly;
            options.Discovery.DisableConventionalDiscovery().IncludeType(typeof(HandledHandler));
            options.PersistMessagesWithPostgresql(connectionString, "wolverine");
            options.UseEntityFrameworkCoreTransactions();
            options.Policies.UseDurableLocalQueues();
        });
        builder.Services.AddWolverineObserver(observer);
        using var host = builder.Build();
        await host.StartAsync(Token);

        await using var scope = host.Services.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IDbContextOutbox<OrderContext>>();
        await outbox.DbContext.Database.EnsureCreatedAsync(Token);
        await outbox.DbContext.Database.ExecuteSqlRawAsync("""CREATE TABLE IF NOT EXISTS "Orders" ("Id" serial PRIMARY KEY)""", Token);
        outbox.DbContext.Orders.Add(new OrderRow());
        await outbox.PublishAsync(new Handled(7));

        // Queued in the outbox, but nothing has been committed.
        await observer.Sent.ShouldNotContain<Handled>().Within(TimeSpan.FromSeconds(1)).VerifyAsync(Token);

        await outbox.SaveChangesAndFlushMessagesAsync(Token);

        await observer.Handled.ShouldContain<Handled>().Within(Window).VerifyAsync(Token);
        await observer.Sent.ShouldContain<Handled>().VerifyAsync(Token);
        Assert.Single(observer.Sent.Messages);
        Assert.Single(observer.Handled.Messages);

        await host.StopAsync(Token);
    }
}
