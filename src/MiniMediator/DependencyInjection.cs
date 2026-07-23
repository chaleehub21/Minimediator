using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiniMediator;

public sealed class MediatorConfiguration
{
    internal List<Assembly> Assemblies { get; } = new();
    internal List<(Type ServiceType, Type ImplementationType)> Behaviors { get; } = new();

    /// <summary>Lifetime for the mediator and the scanned handlers. Transient by default.</summary>
    public ServiceLifetime Lifetime { get; set; } = ServiceLifetime.Transient;

    public MediatorConfiguration RegisterServicesFromAssembly(Assembly assembly)
    {
        Assemblies.Add(assembly);
        return this;
    }

    public MediatorConfiguration RegisterServicesFromAssemblyContaining<TMarker>()
        => RegisterServicesFromAssembly(typeof(TMarker).Assembly);

    public MediatorConfiguration RegisterServicesFromAssemblyContaining(Type marker)
        => RegisterServicesFromAssembly(marker.Assembly);

    /// <summary>Add a closed pipeline behavior, e.g. AddBehavior(typeof(IPipelineBehavior&lt;Foo,Bar&gt;), typeof(FooBehavior)).</summary>
    public MediatorConfiguration AddBehavior(Type serviceType, Type implementationType)
    {
        Behaviors.Add((serviceType, implementationType));
        return this;
    }

    /// <summary>Add an open-generic behavior applied to every request, e.g. AddOpenBehavior(typeof(LoggingBehavior&lt;,&gt;)).</summary>
    public MediatorConfiguration AddOpenBehavior(Type openBehaviorType)
    {
        Behaviors.Add((typeof(IPipelineBehavior<,>), openBehaviorType));
        return this;
    }
}

public static class MediatorServiceCollectionExtensions
{
    public static IServiceCollection AddMediator(
        this IServiceCollection services,
        Action<MediatorConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var config = new MediatorConfiguration();
        configure(config);

        if (config.Assemblies.Count == 0)
            throw new InvalidOperationException(
                "No assemblies registered. Call RegisterServicesFromAssembly / RegisterServicesFromAssemblyContaining.");

        var lifetime = config.Lifetime;

        services.TryAdd(new ServiceDescriptor(typeof(IMediator), typeof(Mediator), lifetime));
        services.TryAdd(new ServiceDescriptor(typeof(ISender), sp => sp.GetRequiredService<IMediator>(), lifetime));
        services.TryAdd(new ServiceDescriptor(typeof(IPublisher), sp => sp.GetRequiredService<IMediator>(), lifetime));

        // Behaviors are order-sensitive, so register them first (and let duplicates through).
        foreach (var (serviceType, implementationType) in config.Behaviors)
            services.Add(new ServiceDescriptor(serviceType, implementationType, lifetime));

        foreach (var assembly in config.Assemblies.Distinct())
            ScanAssembly(services, assembly, lifetime);

        return services;
    }

    private static void ScanAssembly(IServiceCollection services, Assembly assembly, ServiceLifetime lifetime)
    {
        foreach (var type in assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface || type.IsGenericTypeDefinition)
                continue;

            foreach (var iface in type.GetInterfaces())
            {
                if (!iface.IsGenericType)
                    continue;

                var definition = iface.GetGenericTypeDefinition();
                if (definition == typeof(IRequestHandler<,>) || definition == typeof(INotificationHandler<>))
                {
                    // Notification handlers use Add (many per notification); request handlers are effectively one.
                    services.Add(new ServiceDescriptor(iface, type, lifetime));
                }
            }
        }
    }
}
