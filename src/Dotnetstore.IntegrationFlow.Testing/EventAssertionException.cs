using Dotnetstore.IntegrationFlow.Messaging;

namespace Dotnetstore.IntegrationFlow.Testing;

/// <summary>An event assertion was not met.</summary>
public sealed class EventAssertionException(string message, IReadOnlyList<ObservedMessage> observed)
    : IntegrationFlowException(message)
{
    /// <summary>Everything the log contained when the assertion failed.</summary>
    public IReadOnlyList<ObservedMessage> Observed { get; } = observed;
}
