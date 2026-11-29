using System.Collections.Concurrent;

namespace Dotnetstore.IntegrationFlow.Wolverine.Tests;

public sealed record Handled(int Id);

public sealed record Refused(int Id);

public sealed record Flaky(int Id);

public sealed record Started(int Id);

public sealed record Followed(int Id);

public sealed record Remote(int Id);

public static class HandledHandler
{
    public static void Handle(Handled message) => ArgumentNullException.ThrowIfNull(message);
}

public static class RefusedHandler
{
    public static void Handle(Refused message) => throw new InvalidOperationException($"no {message.Id}");
}

public static class FlakyHandler
{
    private static readonly ConcurrentDictionary<int, int> Runs = new();

    // Fails twice for each message.
    public static void Handle(Flaky message)
    {
        if (Runs.AddOrUpdate(message.Id, 1, (_, runs) => runs + 1) < 3)
        {
            throw new TimeoutException();
        }
    }
}

public static class StartedHandler
{
    public static Followed Handle(Started message) => new(message.Id);
}

public static class FollowedHandler
{
    public static void Handle(Followed message) => ArgumentNullException.ThrowIfNull(message);
}

public static class RemoteHandler
{
    public static void Handle(Remote message) => ArgumentNullException.ThrowIfNull(message);
}
