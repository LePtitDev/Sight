# Sight.IoC.MsDI

[![](https://img.shields.io/nuget/v/Sight.IoC.MsDI.svg)](https://www.nuget.org/packages/Sight.IoC.MsDI/)

This library implement some extension methods for Sight.IoC to support the Microsoft Dependency Injection.

## How to use?

*Thoses methods are extensions for `Sight.IoC` classes, see `Sight.IoC` documentation [here](../Sight.IoC/README.md).*

### Getting a `IServiceProvider` wrapped to a `ITypeResolver`

```csharp
container.RegisterType<MyService1>();

var provider = container.GetServiceProvider();

var service1 = provider.GetService<MyService1>(); // = MyService1

container.RegisterType<MyService2>();

var service1 = provider.GetService<MyService2>(); // = MyService2
```

### Build a `IServiceProvider` from a `ITypeResolver`

```csharp
container.RegisterType<MyService1>();

var provider = container.BuildServiceProvider();

var service1 = provider.GetService<MyService1>(); // = MyService1

container.RegisterType<MyService2>();

var service1 = provider.GetService<MyService2>(); // = null
```

You can also build only the `IServiceCollection`

```csharp
var services = container.BuildServicesCollection();
```

### Register services from `IServiceCollection`

```csharp
var services = new ServiceCollection();
services.AddLogging();
services.AddOptions();
services.AddHttpClient();

container.RegisterServicesCollection(services);

var provider = container.GetServiceProvider();
var loggerFactory = provider.GetRequiredService<ILoggerFactory>(); // always the same instance
var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient();
```

The semantic of Microsoft Dependency Injection is respected:

| Microsoft DI | Sight.IoC |
| --- | --- |
| `ServiceLifetime.Singleton` | `Lifetime.Singleton` (created once, atomically) |
| `ServiceLifetime.Transient` | `Lifetime.Transient` |
| `ServiceLifetime.Scoped` | instance of the **root scope**: a singleton of the container |
| `ImplementationInstance` | instance, **not** owned (never disposed by the container) |
| `ImplementationType` | type resolved with constructor injection, open generics included |
| `ImplementationFactory` | factory called with an `IServiceProvider` over the container |
| keyed services | **not supported**: `RegisterServicesCollection` throws an `IoCException` that names the service and the key, and registers nothing |

Singletons (and scoped services) created from the collection are owned by the container, they are disposed when it is disposed (see `Sight.IoC` documentation).

`IServiceProvider`, `IServiceScopeFactory` and `IServiceProviderIsService` are registered in the container (unless you already registered them).
Scopes are minimal: a scope resolves from the container, so scoped services are shared with the root scope and disposing a scope never disposes a singleton.
`GetServiceProvider()` also supports `GetRequiredService`, `CreateScope()` and `IServiceProviderIsService`.
