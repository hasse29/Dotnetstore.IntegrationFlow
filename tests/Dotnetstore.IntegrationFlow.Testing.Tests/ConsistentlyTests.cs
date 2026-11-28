using Microsoft.Extensions.Time.Testing;

namespace Dotnetstore.IntegrationFlow.Testing.Tests;

public class ConsistentlyTests
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private readonly FakeTimeProvider _time = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A pause longer than the window leaves two checks: one at once and one when the window ends.
    private ConsistentlyAssertion TwoChecks(Func<CancellationToken, Task<bool>> condition) =>
        Consistently.That(condition).For(Window).PollingEvery(TimeSpan.FromMinutes(1)).WithTimeProvider(_time);

    [Fact]
    public async Task Succeeds_only_when_the_window_has_passed()
    {
        var checks = 0;
        var verify = TwoChecks(_ => Task.FromResult(++checks > 0)).VerifyAsync(Token);
        Assert.False(verify.IsCompleted);

        _time.Advance(Window);
        await verify;

        Assert.Equal(2, checks);
    }

    [Fact]
    public async Task Fails_when_the_condition_stops_holding()
    {
        var holds = true;
        var verify = TwoChecks(_ => Task.FromResult(holds)).DescribedAs("the rows to remain").VerifyAsync(Token);

        holds = false;
        _time.Advance(Window);

        var error = await Assert.ThrowsAsync<ConsistentlyAssertionException>(() => verify);
        Assert.Equal(
            "Expected the rows to remain for 00:00:30, but check 2, 00:00:30 after the first, returned false.",
            error.Message);
    }

    [Fact]
    public async Task An_error_is_not_taken_as_unchanged()
    {
        var error = await Assert.ThrowsAsync<ConsistentlyAssertionException>(
            () => TwoChecks(_ => throw new InvalidOperationException("refused")).VerifyAsync(Token));

        Assert.EndsWith("failed: refused", error.Message, StringComparison.Ordinal);
        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    [Fact]
    public async Task A_check_that_never_finishes_fails()
    {
        var never = new TaskCompletionSource<bool>();
        var verify = TwoChecks(_ => never.Task).VerifyAsync(Token);

        _time.Advance(Window);

        var error = await Assert.ThrowsAsync<ConsistentlyAssertionException>(() => verify);
        Assert.EndsWith("did not finish within 00:00:30.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_a_failed_assertion()
    {
        using var cancellation = new CancellationTokenSource();
        var verify = TwoChecks(_ => Task.FromResult(true)).VerifyAsync(cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => verify);
    }

    [Fact]
    public async Task The_window_is_required() =>
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Consistently.That(_ => Task.FromResult(true)).VerifyAsync(Token));
}
