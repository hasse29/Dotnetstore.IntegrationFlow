using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Dotnetstore.IntegrationFlow.Messaging;
using Microsoft.Extensions.Time.Testing;

namespace Dotnetstore.IntegrationFlow.Testing.Tests;

public sealed record Created(int Id);

public sealed record Shipped(int Id);

/// <summary>A message log that a test fills by hand.</summary>
internal sealed class FakeLog : IMessageLog
{
    private readonly List<ObservedMessage> _messages = [];
    private readonly Channel<bool> _changes = Channel.CreateUnbounded<bool>();

    public IReadOnlyList<ObservedMessage> Messages
    {
        get
        {
            lock (_messages)
            {
                return [.. _messages];
            }
        }
    }

    public Exception? Failure { get; set; }

    public FakeLog Add(object? payload, string? correlationId = null)
    {
        lock (_messages)
        {
            _messages.Add(new ObservedMessage
            {
                Source = "events",
                RoutingKey = "key",
                Body = "secret"u8.ToArray(),
                ReceivedAt = default,
                CorrelationId = correlationId,
                Payload = payload,
            });
        }

        _changes.Writer.TryWrite(true);
        return this;
    }

    public FakeLog AddUnreadable(Exception error)
    {
        lock (_messages)
        {
            _messages.Add(new ObservedMessage
            {
                Source = "events",
                RoutingKey = "key",
                Body = default,
                ReceivedAt = default,
                PayloadError = error,
            });
        }

        _changes.Writer.TryWrite(true);
        return this;
    }

    public FakeLog End()
    {
        _changes.Writer.TryComplete();
        return this;
    }

    // Supports one reader at a time, which is all these tests need.
    public async IAsyncEnumerable<ObservedMessage> ReadAllAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var index = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var messages = Messages;

            if (index < messages.Count)
            {
                yield return messages[index++];
            }
            else if (Failure is not null)
            {
                throw Failure;
            }
            else if (!await _changes.Reader.WaitToReadAsync(cancellationToken))
            {
                yield break;
            }
            else
            {
                _changes.Reader.TryRead(out _);
            }
        }
    }
}

public class PayloadErrorDescriptionTests
{
    [Fact]
    public async Task Only_our_own_error_messages_are_printed()
    {
        var log = new FakeLog()
            .AddUnreadable(new IntegrationFlowException("use the other observer"))
            .AddUnreadable(new FormatException("quotes secret body"))
            .End();

        var failure = await Assert.ThrowsAsync<EventAssertionException>(
            () => log.ShouldContain<Created>().VerifyAsync(TestContext.Current.CancellationToken));

        Assert.Contains("use the other observer", failure.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(FormatException), failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", failure.Message, StringComparison.Ordinal);
    }
}

public class EventAssertionTests
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private readonly FakeLog _log = new();
    private readonly FakeTimeProvider _time = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private EventAssertion<Created> Contain() => _log.ShouldContain<Created>().Within(Window).WithTimeProvider(_time);

    [Fact]
    public async Task Succeeds_as_soon_as_a_match_arrives()
    {
        var verify = Contain().Where(created => created.Id == 2).VerifyAsync(Token);
        _log.Add(new Created(1)).Add(new Shipped(2));
        Assert.False(verify.IsCompleted);

        _log.Add(new Created(2));

        Assert.Equal([new Created(2)], await verify);
    }

    [Fact]
    public async Task Failure_lists_what_was_observed_without_bodies()
    {
        _log.Add(new Shipped(1), "abc").Add(null);
        var verify = Contain().WithCorrelationId("abc").VerifyAsync(Token);

        _time.Advance(Window);

        var error = await Assert.ThrowsAsync<EventAssertionException>(() => verify);
        Assert.Equal(
            string.Join(
                Environment.NewLine,
                "Expected at least 1 Created within 00:00:30, but found 0.",
                "Correlation ID: abc",
                "Observed 2 messages:",
                "- Shipped from 'events', routing key 'key', correlation ID abc",
                "- (not deserialized) from 'events', routing key 'key'"),
            error.Message);
        Assert.DoesNotContain("secret", error.Message, StringComparison.Ordinal);
        Assert.Equal(2, error.Observed.Count);
    }

    [Fact]
    public async Task Correlation_and_message_conditions_filter()
    {
        _log.Add(new Created(1), "other").Add(new Created(2), "mine");

        var matches = await Contain()
            .WithCorrelationId("mine")
            .WhereMessage(message => message.Source == "events")
            .VerifyAsync(Token);

        Assert.Equal([new Created(2)], matches);
    }

    [Fact]
    public async Task AtLeast_waits_for_the_count()
    {
        _log.Add(new Created(1));
        var verify = Contain().AtLeast(2).VerifyAsync(Token);
        Assert.False(verify.IsCompleted);

        _log.Add(new Created(2));

        Assert.Equal(2, (await verify).Count);
    }

    [Fact]
    public async Task Exactly_uses_the_whole_window()
    {
        _log.Add(new Created(1));
        var verify = Contain().Exactly(1).VerifyAsync(Token);
        Assert.False(verify.IsCompleted);

        _time.Advance(Window);

        Assert.Single(await verify);
    }

    [Fact]
    public async Task Exactly_fails_as_soon_as_there_are_too_many()
    {
        _log.Add(new Created(1)).Add(new Created(1));

        var error = await Assert.ThrowsAsync<EventAssertionException>(() => Contain().Exactly(1).VerifyAsync(Token));

        Assert.StartsWith("Expected exactly 1 Created", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NotContain_succeeds_only_after_the_window()
    {
        var verify = _log.ShouldNotContain<Created>().Within(Window).WithTimeProvider(_time).VerifyAsync(Token);
        _log.Add(new Shipped(1));
        Assert.False(verify.IsCompleted);

        _time.Advance(Window);

        Assert.Empty(await verify);
    }

    [Fact]
    public async Task NotContain_fails_when_the_message_arrives()
    {
        var verify = _log.ShouldNotContain<Created>().Within(Window).WithTimeProvider(_time).VerifyAsync(Token);

        _log.Add(new Created(1));

        await Assert.ThrowsAsync<EventAssertionException>(() => verify);
    }

    [Fact]
    public async Task Absence_needs_a_window_and_a_log_that_lasts_for_it()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _log.ShouldNotContain<Created>().VerifyAsync(Token));
        _log.End();

        var error = await Assert.ThrowsAsync<EventAssertionException>(
            () => _log.ShouldNotContain<Created>().Within(Window).VerifyAsync(Token));

        Assert.Contains("Observation ended", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task An_unreadable_message_prevents_an_exact_count(int matches)
    {
        _log.AddUnreadable(new IntegrationFlowException("no fit"));

        for (var id = 0; id < matches; id++)
        {
            _log.Add(new Created(id));
        }

        var verify = Contain().Exactly(matches).VerifyAsync(Token);
        _time.Advance(Window);

        var error = await Assert.ThrowsAsync<EventAssertionException>(() => verify);
        Assert.Contains("1 message(s) could not be read", error.Message, StringComparison.Ordinal);
        Assert.Contains("no fit", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unreadable_messages_can_be_ignored_or_ruled_out()
    {
        _log.AddUnreadable(new IntegrationFlowException("no fit"));
        EventAssertion<Created> Absent() => _log.ShouldNotContain<Created>().Within(Window).WithTimeProvider(_time);

        var ignoring = Absent().IgnoringUnreadableMessages().VerifyAsync(Token);
        _time.Advance(Window);
        Assert.Empty(await ignoring);

        // The unreadable message has no correlation ID and is from 'events'.
        var byCorrelation = Absent().WithCorrelationId("mine").VerifyAsync(Token);
        _time.Advance(Window);
        Assert.Empty(await byCorrelation);

        var bySource = Absent().WhereMessage(message => message.Source == "elsewhere").VerifyAsync(Token);
        _time.Advance(Window);
        Assert.Empty(await bySource);
    }

    [Fact]
    public async Task A_condition_that_needs_the_payload_does_not_rule_out_an_unreadable_message()
    {
        _log.AddUnreadable(new IntegrationFlowException("no fit"));

        var verify = _log.ShouldNotContain<Created>()
            .WhereMessage(message => ((Created)message.Payload!).Id == 1)
            .Within(Window)
            .WithTimeProvider(_time)
            .VerifyAsync(Token);
        _time.Advance(Window);

        await Assert.ThrowsAsync<EventAssertionException>(() => verify);
    }

    [Fact]
    public async Task A_message_that_was_not_meant_to_be_read_does_not_count_against_absence()
    {
        _log.Add(null);

        var verify = _log.ShouldNotContain<Created>().Within(Window).WithTimeProvider(_time).VerifyAsync(Token);
        _time.Advance(Window);

        Assert.Empty(await verify);
    }

    [Fact]
    public async Task A_broken_observation_is_not_reported_as_absence()
    {
        _log.Failure = new IntegrationFlowException("lost");

        var error = await Assert.ThrowsAsync<IntegrationFlowException>(
            () => _log.ShouldNotContain<Created>().Within(Window).VerifyAsync(Token));

        Assert.Equal("lost", error.Message);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_a_failed_assertion()
    {
        using var cancellation = new CancellationTokenSource();
        var verify = Contain().VerifyAsync(cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => verify);
    }

    [Fact]
    public async Task WaitFor_returns_the_first_match()
    {
        _log.Add(new Created(1)).Add(new Created(2));

        Assert.Equal(new Created(2), await _log.WaitForAsync<Created>(c => c.Id > 1, cancellationToken: Token));
    }

    [Fact]
    public async Task Order_allows_other_messages_in_between()
    {
        _log.Add(new Created(1)).Add(new Created(9)).Add(new Shipped(1));

        await _log.ShouldContainInOrder().Then<Created>(c => c.Id == 1).Then<Shipped>().VerifyAsync(Token);
    }

    [Fact]
    public async Task Wrong_order_names_the_missing_step()
    {
        _log.Add(new Shipped(1)).Add(new Created(1)).End();

        var error = await Assert.ThrowsAsync<EventAssertionException>(
            () => _log.ShouldContainInOrder().Then<Created>().Then<Shipped>().VerifyAsync(Token));

        Assert.Contains("Missing from step 2: Shipped", error.Message, StringComparison.Ordinal);
    }
}

public class EventuallyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Polls_until_true_and_tolerates_errors()
    {
        var checks = 0;

        await Eventually
            .That(_ => ++checks switch
            {
                1 => throw new InvalidOperationException("not yet"),
                2 => Task.FromResult(false),
                _ => Task.FromResult(true),
            })
            .PollingEvery(TimeSpan.FromMilliseconds(1))
            .VerifyAsync(Token);

        Assert.Equal(3, checks);
    }

    [Fact]
    public async Task Timeout_reports_the_description_and_last_error()
    {
        var time = new FakeTimeProvider();
        var verify = Eventually
            .That(_ => throw new InvalidOperationException("refused"))
            .DescribedAs("the order to be processed")
            .Within(TimeSpan.FromSeconds(5))
            .PollingEvery(TimeSpan.FromMinutes(1))
            .WithTimeProvider(time)
            .VerifyAsync(Token);

        time.Advance(TimeSpan.FromSeconds(5));

        var error = await Assert.ThrowsAsync<EventuallyAssertionException>(() => verify);
        Assert.Equal(
            "Waited 00:00:05 for the order to be processed, checking 1 time(s). The last check failed: refused",
            error.Message);
    }

    public static TheoryData<object?, string> Values => new()
    {
        { 2, "2" },
        { 1.5, "1.5" },
        { null, "null" },
        { "pending", "\"pending\"" },
        { new List<int> { 1, 2 }, "[1, 2]" },
        { Enumerable.Range(1, 100), "[1, 2, 3, 4, 5, 6, 7, 8, 9, 10, ...]" },
        { new string('a', 600), "\"" + new string('a', 499) + "..." },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public async Task Timeout_reports_the_last_value(object? value, string described)
    {
        var time = new FakeTimeProvider();
        var verify = Eventually
            .That(_ => Task.FromResult(value), _ => false)
            .PollingEvery(TimeSpan.FromMinutes(1))
            .WithTimeProvider(time)
            .VerifyAsync(Token);

        time.Advance(TimeSpan.FromSeconds(10));

        var error = await Assert.ThrowsAsync<EventuallyAssertionException>(() => verify);
        Assert.EndsWith($"checking 1 time(s). The last value was {described}.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_single_use_sequence_is_left_to_the_condition()
    {
        var queue = new Queue<int>([1, 2, 3]);

        // Reading it takes the items away, as a data reader or a channel would.
        IEnumerable<int> Drain()
        {
            while (queue.TryDequeue(out var item))
            {
                yield return item;
            }
        }

        await Eventually.That(_ => Task.FromResult(Drain()), items => items.Count() == 3).VerifyAsync(Token);
    }

    [Fact]
    public async Task A_sequence_is_not_read_again_to_describe_it()
    {
        var reads = 0;

        IEnumerable<int> Lazy()
        {
            reads++;
            yield return 1;
        }

        var time = new FakeTimeProvider();
        var verify = Eventually
            .That(_ => Task.FromResult(Lazy()), items => items.Count() > 1)
            .PollingEvery(TimeSpan.FromMinutes(1))
            .WithTimeProvider(time)
            .VerifyAsync(Token);

        time.Advance(TimeSpan.FromSeconds(10));

        var error = await Assert.ThrowsAsync<EventuallyAssertionException>(() => verify);
        Assert.Contains("a sequence, which is not read again", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, reads);
    }

    [Fact]
    public async Task A_second_verification_does_not_report_what_the_first_saw()
    {
        var time = new FakeTimeProvider();
        var never = new TaskCompletionSource<int>();
        var observation = Task.FromResult(5);
        var assertion = Eventually
            .That(_ => observation, _ => false)
            .PollingEvery(TimeSpan.FromMinutes(1))
            .WithTimeProvider(time);

        async Task<string> FailureAsync()
        {
            var verify = assertion.VerifyAsync(Token);
            time.Advance(TimeSpan.FromSeconds(10));
            return (await Assert.ThrowsAsync<EventuallyAssertionException>(() => verify)).Message;
        }

        Assert.Contains("The last value was 5.", await FailureAsync(), StringComparison.Ordinal);

        observation = never.Task;

        Assert.DoesNotContain("The last value", await FailureAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_expected_value_passes()
    {
        var count = 3;

        await Eventually.That(_ => Task.FromResult(--count), value => value == 0)
            .PollingEvery(TimeSpan.FromMilliseconds(1))
            .VerifyAsync(Token);

        Assert.Equal(0, count);
    }

    [Fact]
    public async Task A_condition_that_ignores_the_token_is_still_bounded()
    {
        var time = new FakeTimeProvider();
        var never = new TaskCompletionSource<bool>();
        var verify = Eventually.That(_ => never.Task).WithTimeProvider(time).VerifyAsync(Token);

        time.Advance(TimeSpan.FromSeconds(10));

        await Assert.ThrowsAsync<EventuallyAssertionException>(() => verify);
    }
}
