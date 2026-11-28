using System.Collections.Concurrent;
using System.Diagnostics;

namespace Dotnetstore.IntegrationFlow.Testing.Tests;

public sealed record Traced(int Id);

public sealed class AssertionTelemetryTests
{
    [Fact]
    public async Task Assertions_are_traced_with_their_outcome_and_without_payloads()
    {
        // Listeners are process-wide, so only the activities of this payload type are looked at.
        var activities = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == IntegrationFlowDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activities.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        var log = new FakeLog().Add(new Traced(7)).End();
        var token = TestContext.Current.CancellationToken;

        await log.ShouldContain<Traced>().VerifyAsync(token);
        await Assert.ThrowsAsync<EventAssertionException>(
            () => log.ShouldContain<Traced>().AtLeast(2).VerifyAsync(token));

        var traced = activities
            .Where(activity => Equals(activity.GetTagItem("integrationflow.assertion.subject"), nameof(Traced)))
            .ToArray();
        Assert.Equal([ActivityStatusCode.Unset, ActivityStatusCode.Error], traced.Select(activity => activity.Status));
        Assert.All(traced, activity => Assert.Equal(2, activity.TagObjects.Count()));
    }
}
