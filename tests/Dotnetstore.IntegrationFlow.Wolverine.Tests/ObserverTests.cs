using System.Net;
using System.Net.Sockets;
using Dotnetstore.IntegrationFlow.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using global::Wolverine;
using global::Wolverine.ErrorHandling;
using global::Wolverine.Transports.Tcp;

namespace Dotnetstore.IntegrationFlow.Wolverine.Tests;

/// <summary>Local queues and Wolverine's TCP transport need no Docker.</summary>
public sealed class ObserverTests : IAsyncLifetime
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private readonly WolverineObserver _observer = new();
    private IHost? _host;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IMessageBus Bus => _host!.Services.GetRequiredService<IMessageBus>();

    public async ValueTask InitializeAsync()
    {
        var port = FreePort();
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.UseWolverine(options =>
        {
            options.ApplicationAssembly = typeof(ObserverTests).Assembly;
            options.Discovery.DisableConventionalDiscovery()
                .IncludeType(typeof(HandledHandler))
                .IncludeType(typeof(RefusedHandler))
                .IncludeType(typeof(FlakyHandler))
                .IncludeType(typeof(StartedHandler))
                .IncludeType(typeof(FollowedHandler))
                .IncludeType(typeof(RemoteHandler));
            options.ListenAtPort(port);
            options.PublishMessage<Remote>().ToPort(port);
            options.OnException<TimeoutException>().RetryTimes(2);
        });

        // As a test would add it to an application it does not configure itself.
        builder.Services.AddWolverineObserver(_observer);
        _host = builder.Build();
        await _host.StartAsync(Token);
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync(CancellationToken.None);
            _host.Dispose();
        }

        _observer.Dispose();
    }

    [Fact]
    public async Task Sent_and_handled_are_separate_logs()
    {
        await Bus.PublishAsync(new Handled(1));

        var handled = await _observer.Handled.ShouldContain<Handled>().Within(Window).VerifyAsync(Token);
        var sent = await _observer.Sent.ShouldContain<Handled>().VerifyAsync(Token);

        Assert.Equal(new Handled(1), Assert.Single(handled));
        Assert.Equal(new Handled(1), Assert.Single(sent));
        Assert.Single(_observer.Handled.Messages);
        Assert.Single(_observer.Sent.Messages);
        Assert.Empty(_observer.Failed.Messages);
        Assert.StartsWith("local://", _observer.Handled.Messages[0].Source, StringComparison.Ordinal);
        Assert.Equal(_observer.Sent.Messages[0].MessageId, _observer.Handled.Messages[0].MessageId);
        Assert.NotNull(_observer.Handled.Messages[0].CorrelationId);
    }

    [Fact]
    public async Task A_message_that_cannot_be_handled_is_failed_and_not_handled()
    {
        await Bus.PublishAsync(new Refused(2));

        await _observer.Failed.ShouldContain<Refused>()
            .WhereMessage(message => message.Failure is InvalidOperationException)
            .Within(Window)
            .VerifyAsync(Token);

        Assert.Empty(_observer.Handled.Messages);
        Assert.Single(_observer.Sent.Messages);
    }

    [Fact]
    public async Task Retries_end_in_one_handled_entry()
    {
        await Bus.PublishAsync(new Flaky(3));

        await _observer.Handled.ShouldContain<Flaky>().Within(Window).VerifyAsync(Token);

        Assert.Single(_observer.Handled.Messages);
        Assert.Empty(_observer.Failed.Messages);
    }

    [Fact]
    public async Task Messages_returned_by_a_handler_are_seen()
    {
        await Bus.PublishAsync(new Started(4));

        await _observer.Handled.ShouldContain<Followed>().Within(Window).VerifyAsync(Token);
        await _observer.Sent.ShouldContain<Followed>().VerifyAsync(Token);
    }

    [Fact]
    public async Task A_transport_is_observed_too()
    {
        await Bus.PublishAsync(new Remote(5));

        await _observer.Handled.ShouldContain<Remote>().Within(Window).VerifyAsync(Token);
        await _observer.Sent.ShouldContain<Remote>().VerifyAsync(Token);

        Assert.StartsWith("tcp://", Assert.Single(_observer.Sent.Messages).Source, StringComparison.Ordinal);
        Assert.Single(_observer.Handled.Messages);
    }

    [Fact]
    public async Task Invoking_directly_is_not_recorded()
    {
        await Bus.InvokeAsync(new Handled(6), Token);

        Assert.Empty(_observer.Sent.Messages);
        Assert.Empty(_observer.Handled.Messages);
    }

    [Fact]
    public async Task Disposing_ends_the_logs()
    {
        _observer.Dispose();

        var error = await Assert.ThrowsAsync<EventAssertionException>(
            () => _observer.Handled.ShouldNotContain<Handled>().Within(Window).VerifyAsync(Token));

        Assert.Contains("Observation ended", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_observer_is_refused()
    {
        var services = new ServiceCollection();
        using var first = new WolverineObserver();
        using var second = new WolverineObserver();

        services.AddWolverineObserver(first);
        var count = services.Count;
        services.AddWolverineObserver(first);

        Assert.Equal(count, services.Count);
        Assert.Throws<InvalidOperationException>(() => services.AddWolverineObserver(second));
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
