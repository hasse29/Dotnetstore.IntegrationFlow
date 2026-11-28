namespace Dotnetstore.IntegrationFlow;

/// <summary>The base class for errors raised by Dotnetstore.IntegrationFlow.</summary>
public class IntegrationFlowException : Exception
{
    /// <summary>Creates the exception.</summary>
    public IntegrationFlowException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    public IntegrationFlowException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and a cause.</summary>
    public IntegrationFlowException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
