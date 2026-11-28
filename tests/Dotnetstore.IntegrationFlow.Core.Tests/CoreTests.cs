using Dotnetstore.IntegrationFlow.Providers;

namespace Dotnetstore.IntegrationFlow.Core.Tests;

public class CoreTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-1, 1)]
    public void Readiness_options_require_positive_values(int interval, int timeout) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ReadinessOptions(TimeSpan.FromSeconds(interval), TimeSpan.FromSeconds(timeout)));

    [Fact]
    public void Readiness_timeout_message_includes_the_last_probe()
    {
        var cause = new InvalidOperationException("refused");

        var error = new ReadinessTimeoutException(
            "db", TimeSpan.FromSeconds(5), ReadinessResult.NotReady("port closed", cause));

        Assert.Equal("Resource 'db' did not become ready within 00:00:05. Last probe: port closed", error.Message);
        Assert.Same(cause, error.InnerException);
    }

    [Fact]
    public void Readiness_timeout_message_says_when_no_probe_completed()
    {
        var error = new ReadinessTimeoutException("db", TimeSpan.FromSeconds(5), lastResult: null);

        Assert.EndsWith("No readiness probe completed.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Shutdown_exception_names_every_failed_resource()
    {
        var error = new EnvironmentShutdownException(
        [
            new ResourceShutdownException("db", new InvalidOperationException("one")),
            new ResourceShutdownException("queue", new InvalidOperationException("two")),
        ]);

        Assert.Contains("'db'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'queue'", error.Message, StringComparison.Ordinal);
    }
}
