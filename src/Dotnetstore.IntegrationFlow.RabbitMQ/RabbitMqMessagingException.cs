namespace Dotnetstore.IntegrationFlow.RabbitMQ;

/// <summary>A broker operation or an observation failed.</summary>
public sealed class RabbitMqMessagingException(string message, Exception? innerException = null)
    : IntegrationFlowException(message, innerException);
