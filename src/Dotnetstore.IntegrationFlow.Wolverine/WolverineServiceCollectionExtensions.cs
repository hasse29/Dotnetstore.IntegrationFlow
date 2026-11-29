using Dotnetstore.IntegrationFlow.Wolverine;
using Microsoft.Extensions.DependencyInjection;
using Wolverine;

namespace Dotnetstore.IntegrationFlow;

/// <summary>Registers Wolverine observation in an application under test.</summary>
public static class WolverineServiceCollectionExtensions
{
    private const string ServiceKey = "Dotnetstore.IntegrationFlow";

    /// <summary>
    /// Connects <paramref name="observer"/> to Wolverine in this application, for example from
    /// <c>ConfigureTestServices</c>. The observer stays owned by the caller.
    /// </summary>
    /// <remarks>
    /// This turns on Wolverine's wire tap for every endpoint. It replaces a wire tap the application
    /// has configured, and only one observer can be registered in an application.
    /// </remarks>
    /// <param name="services">The application's services.</param>
    /// <param name="observer">Records what Wolverine does.</param>
    public static IServiceCollection AddWolverineObserver(
        this IServiceCollection services,
        WolverineObserver observer)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(observer);

        var registered = services.FirstOrDefault(
            service => service.ServiceType == typeof(IWireTap) && Equals(service.ServiceKey, ServiceKey));

        if (registered is not null)
        {
            // Wolverine would use only the last one, and the other would claim that nothing happened.
            return ReferenceEquals(registered.KeyedImplementationInstance, observer.WireTap)
                ? services
                : throw new InvalidOperationException("The application already has another WolverineObserver.");
        }

        services.AddKeyedSingleton<IWireTap>(ServiceKey, observer.WireTap);
        services.AddSingleton<IWolverineExtension>(new ObserverExtension());
        return services;
    }

    private sealed class ObserverExtension : IWolverineExtension
    {
        public void Configure(WolverineOptions options)
        {
            options.Policies.AllListeners(listener => listener.UseWireTap(ServiceKey));
            options.Policies.AllSenders(sender => sender.UseWireTap(ServiceKey));
            options.Policies.AllLocalQueues(queue => queue.UseWireTap(ServiceKey));
        }
    }
}
