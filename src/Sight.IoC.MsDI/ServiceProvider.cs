using System;
using Microsoft.Extensions.DependencyInjection;

namespace Sight.IoC.MsDI;

/// <summary>
/// <see cref="IServiceProvider"/> over a <see cref="ITypeResolver"/>
/// </summary>
internal sealed class ServiceProvider : IServiceProvider, ISupportRequiredService
{
    private readonly ITypeResolver _typeResolver;

    public ServiceProvider(ITypeResolver typeResolver)
    {
        _typeResolver = typeResolver;
    }

    public object? GetService(Type serviceType)
    {
        if (serviceType.IsGenericTypeDefinition)
            return null;

        if (serviceType == typeof(IServiceProvider) || serviceType == typeof(ISupportRequiredService))
            return this;

        var service = _typeResolver.Resolve(serviceType, resolveOptions: new ResolveOptions { IsOptional = true });
        if (service != null)
            return service;

        // Built-in services are provided even if the resolver has no registration for them
        if (serviceType == typeof(IServiceScopeFactory))
            return new ServiceScopeFactory(_typeResolver);

        if (serviceType == typeof(IServiceProviderIsService))
            return new ServiceProviderIsService(_typeResolver);

        return null;
    }

    public object GetRequiredService(Type serviceType)
    {
        return GetService(serviceType) ?? _typeResolver.Resolve(serviceType)!;
    }
}

/// <summary>
/// Minimal scope factory: the scope is the root scope, its provider resolves from the resolver and owns nothing
/// </summary>
internal sealed class ServiceScopeFactory : IServiceScopeFactory
{
    private readonly ITypeResolver _typeResolver;

    public ServiceScopeFactory(ITypeResolver typeResolver)
    {
        _typeResolver = typeResolver;
    }

    public IServiceScope CreateScope()
    {
        return new ServiceScope(new ServiceProvider(_typeResolver));
    }

    private sealed class ServiceScope : IServiceScope
    {
        public ServiceScope(IServiceProvider serviceProvider)
        {
            ServiceProvider = serviceProvider;
        }

        public IServiceProvider ServiceProvider { get; }

        public void Dispose()
        {
            // The scope owns nothing: scoped services are instances of the root scope
        }
    }
}

internal sealed class ServiceProviderIsService : IServiceProviderIsService
{
    private readonly ITypeResolver _typeResolver;

    public ServiceProviderIsService(ITypeResolver typeResolver)
    {
        _typeResolver = typeResolver;
    }

    public bool IsService(Type serviceType)
    {
        if (serviceType.IsGenericTypeDefinition)
            return false;

        try
        {
            return _typeResolver.IsResolvable(serviceType);
        }
        catch (IoCException)
        {
            return false;
        }
    }
}
