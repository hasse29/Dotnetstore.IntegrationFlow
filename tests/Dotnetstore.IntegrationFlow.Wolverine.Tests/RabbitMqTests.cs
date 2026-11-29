using Dotnetstore.IntegrationFlow.RabbitMQ;
using Dotnetstore.IntegrationFlow.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using global::Wolverine;
using global::Wolverine.RabbitMQ;

namespace Dotnetstore.IntegrationFlow.Wolverine.Tests;

[Trait("Category", "Docker")]
public sealed class RabbitMqTests
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_message_through_RabbitMQ_is_sent_once_and_handled_once()
    {
        await using var environment = await IntegrationEnvironment.CreateBuilder()
            .WithRabbitMq()
            .BuildAndStartAsync(Token);
        using var observer = new WolverineObserver();

        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.UseWolverine(options =>
        {
            options.ApplicationAssembly = typeof(RabbitMqTests).Assembly;
            options.Discovery.DisableConventionalDiscovery().IncludeType(typeof(RemoteHandler));
            options.UseRabbitMq(new Uri(environment.GetResource<RabbitMqResource>().ConnectionString)).AutoProvision();
            options.PublishMessage<Remote>().ToRabbitQueue("remote");
            options.ListenToRabbitQueue("remote");
        });
        builder.Services.AddWolverineObserver(observer);
        using var host = builder.Build();
        await host.StartAsync(Token);

        await host.Services.GetRequiredService<IMessageBus>().PublishAsync(new Remote(8));

        await observer.Handled.ShouldContain<Remote>().Within(Window).VerifyAsync(Token);
        await observer.Sent.ShouldContain<Remote>().VerifyAsync(Token);
        Assert.StartsWith("rabbitmq://", Assert.Single(observer.Sent.Messages).Source, StringComparison.Ordinal);
        Assert.Single(observer.Handled.Messages);
        Assert.Empty(observer.Failed.Messages);

        await host.StopAsync(Token);
    }
}
