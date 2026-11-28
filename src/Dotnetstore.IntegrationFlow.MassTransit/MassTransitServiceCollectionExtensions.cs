using Dotnetstore.IntegrationFlow.MassTransit;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;

namespace Dotnetstore.IntegrationFlow;

/// <summary>Registers MassTransit observation in an application under test.</summary>
public static class MassTransitServiceCollectionExtensions
{
    /// <summary>
    /// Connects <paramref name="observer"/> to the bus of this application, for example from
    /// <c>ConfigureTestServices</c>. The observer stays owned by the caller.
    /// </summary>
    /// <param name="services">The application's services.</param>
    /// <param name="observer">Records what the bus does.</param>
    public static IServiceCollection AddMassTransitObserver(
        this IServiceCollection services,
        MassTransitObserver observer)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(observer);

        services.AddSingleton<IPublishObserver>(observer.Recorder);
        services.AddSingleton<IReceiveObserver>(observer.Recorder);
        services.AddSingleton<ISendObserver>(observer.Recorder);
        services.AddSingleton<IConfigureReceiveEndpoint>(observer.Recorder);
        return services;
    }
}
