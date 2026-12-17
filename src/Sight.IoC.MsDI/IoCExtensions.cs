using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;

namespace Sight.IoC.MsDI;

/// <summary>
/// Extension methods to support Microsoft Dependency Injection
/// </summary>
public static class IoCExtensions
{
    /// <summary>
    /// Register services from <see cref="IServiceCollection"/>, with the semantic of Microsoft Dependency Injection:
    /// <list type="bullet">
    /// <item><description><see cref="ServiceLifetime.Singleton"/> is a singleton, <see cref="ServiceLifetime.Transient"/> is transient and <see cref="ServiceLifetime.Scoped"/> is an instance of the root scope (a singleton)</description></item>
    /// <item><description>Instances, types (including open generics) and factories are supported. The container owns the singletons it creates, not the instances</description></item>
    /// <item><description><see cref="IServiceProvider"/>, <see cref="IServiceScopeFactory"/> and <see cref="IServiceProviderIsService"/> are registered when they are not</description></item>
    /// </list>
    /// A <see cref="IServiceProvider"/> given in resolve options takes precedence over the registered one when a factory is called
    /// </summary>
    /// <exception cref="IoCException">A keyed service is registered (not supported), nothing is registered in this case</exception>
    public static void RegisterServicesCollection(this ITypeContainer typeContainer, IServiceCollection serviceCollection)
    {
        foreach (var descriptor in serviceCollection)
        {
            if (descriptor.IsKeyedService)
                throw new IoCException($"Keyed services are not supported by Sight.IoC: service '{descriptor.ServiceType}' is registered with the key '{descriptor.ServiceKey}'");
        }

        RegisterInfrastructure(typeContainer);

        foreach (var descriptor in serviceCollection)
        {
            var lifetime = descriptor.Lifetime == ServiceLifetime.Transient ? Lifetime.Transient : Lifetime.Singleton;
            if (descriptor.ImplementationFactory != null)
            {
                var factory = descriptor.ImplementationFactory;
                typeContainer.RegisterProvider(descriptor.ServiceType, (_, o) => factory(ResolveServiceProvider(typeContainer, o)), lifetime);
            }
            else if (descriptor.ImplementationType != null)
            {
                typeContainer.RegisterType(descriptor.ImplementationType, descriptor.ServiceType, lifetime);
            }
            else if (descriptor.ImplementationInstance != null)
            {
                typeContainer.RegisterInstance(descriptor.ServiceType, descriptor.ImplementationInstance);
            }
        }

        static void RegisterInfrastructure(ITypeContainer typeContainer)
        {
            if (!typeContainer.IsRegistered<IServiceProvider>())
                typeContainer.RegisterInstance<IServiceProvider>(new ServiceProvider(typeContainer));

            if (!typeContainer.IsRegistered<IServiceScopeFactory>())
                typeContainer.RegisterInstance<IServiceScopeFactory>(new ServiceScopeFactory(typeContainer));

            if (!typeContainer.IsRegistered<IServiceProviderIsService>())
                typeContainer.RegisterInstance<IServiceProviderIsService>(new ServiceProviderIsService(typeContainer));
        }

        static IServiceProvider ResolveServiceProvider(ITypeResolver typeContainer, ResolveOptions resolveOptions)
        {
            return resolveOptions.AdditionalParameters.OfType<IServiceProvider>().FirstOrDefault() ??
                   resolveOptions.TypedParameters.Select(x => x.Value).OfType<IServiceProvider>().FirstOrDefault() ??
                   resolveOptions.NamedParameters.Select(x => x.Value).OfType<IServiceProvider>().FirstOrDefault() ??
                   typeContainer.Resolve<IServiceProvider>()!;
        }
    }

    /// <summary>
    /// Get a <see cref="IServiceProvider"/> wrapped to a <see cref="ITypeResolver"/>.
    /// It also provides <see cref="IServiceScopeFactory"/> and <see cref="IServiceProviderIsService"/>, and supports <see cref="ServiceProviderServiceExtensions.GetRequiredService(IServiceProvider,Type)"/>.
    /// Scopes are minimal: services of any lifetime are resolved from the container, so disposing a scope never disposes a singleton
    /// </summary>
    public static IServiceProvider GetServiceProvider(this ITypeResolver typeResolver)
    {
        return new ServiceProvider(typeResolver);
    }

    /// <summary>
    /// Build a <see cref="IServiceCollection"/> from services registered in a <see cref="ITypeResolver"/>
    /// </summary>
    public static IServiceCollection BuildServicesCollection(this ITypeResolver typeResolver)
    {
        var serviceCollection = new ServiceCollection();
        foreach (var registration in typeResolver.SafeGetRegistrations())
        {
            foreach (var type in registration.Types)
            {
                serviceCollection.AddTransient(type, _ => registration.Resolver(type, ResolveOptions.Default));
            }
        }

        return serviceCollection;
    }

    /// <summary>
    /// Build a <see cref="IServiceProvider"/> from services registered in a <see cref="ITypeResolver"/>
    /// </summary>
    public static IServiceProvider BuildServiceProvider(this ITypeResolver typeResolver)
    {
        return BuildServicesCollection(typeResolver).BuildServiceProvider();
    }
}
