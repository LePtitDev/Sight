# Sight.IoC

[![](https://img.shields.io/nuget/v/Sight.IoC.svg)](https://www.nuget.org/packages/Sight.IoC/)

This library implement dependency injection (IoC) with named services, auto resolve, registration extensibility and more.

## Why use it?

* Easy to use
* Efficient
* Extensible
* Some cool features:
  * Registration of delegates, types, generics
  * Keyed or non-keyed registrations
  * Thread safe
  * Multiple service implementations support
  * Implementation overridable
  * Injection for types and methods
  * Asynchronous resolution support
  * Unregistered type resolution support
  * ...and more

## Getting started

You can inject and resolve your services by using the `TypeContainer`.

**Example:**
```csharp
var container = new TypeContainer();
container.RegisterType<MyService, IService>();

var service = container.Resolve<IService>(); // = MyService
```

## Benchmarks

A simple senario with 3 dependencies was made to compare `Sight.IoC 0.1.3`, `DryIoc 5.0.1`, `Autofac 6.3.0` and `Microsoft.Extensions.DependencyInjection 6.0.0`.

```md
BenchmarkDotNet=v0.13.1, OS=Windows 10.0.19044.1645 (21H2)
Intel Core i7-6700 CPU 3.40GHz (Skylake), 1 CPU, 8 logical and 4 physical cores
.NET SDK=6.0.202
  [Host]   : .NET 6.0.4 (6.0.422.16404), X64 RyuJIT
  .NET 6.0 : .NET 6.0.4 (6.0.422.16404), X64 RyuJIT

Job=.NET 6.0  Runtime=.NET 6.0

|  Method |      Mean |     Error |    StdDev |    Median |
|-------- |----------:|----------:|----------:|----------:|
|   Sight |  2.659 us | 0.0254 us | 0.0212 us |  2.655 us |
|  DryIoc |  2.287 us | 0.0456 us | 0.1202 us |  2.258 us |
| Autofac | 44.154 us | 0.7919 us | 1.8975 us | 43.286 us |
|    MsDI |  6.367 us | 0.5149 us | 1.5182 us |  6.159 us |
```

## Registration

You can register service with a provider that will return you service. It allow you to initialize your instance with custom code.

**Example:**
```csharp
container.RegisterProvider<IService>((type, options) => new MyService());
```

A provider is not required when you register concrete types, the resolver can auto initialize by injecting dependencies in the constructor.

**Example:**
```csharp
class MyService : IService
{
    public MyService(IDependency dependency)
    {
        // Make something...
    }
}

// In this example IDependency is already injected in container
container.RegisterType<MyService, IService>();

// The container will initialize the service with the registered dependency
var service = container.Resolve<IService>();
```

If you want to control how the service is built while keeping dependency injection, register an expression. Dependencies are declared with `Arg.Of<T>()` (optionally with a constant name) and resolved from the container:

```csharp
container.RegisterExpression<IService>(() => new MyService(Arg.Of<IDependency>(), Arg.Of<IOther>("named")) { Option = true });
```

If you want to register an already initialized service, use:

```csharp
container.RegisterInstance<IService>(new MyService());
```

Generic registrations are supported with same methods.

**Example:**
```csharp
class MyService<T> : IService<T>
{
}

container.RegisterProvider(typeof(IService<>), (t, o) =>
{
    var concreteType = typeof(MyService<>).MakeGenericType(t.GetGenericArguments());
    return Activator.CreateInstance(concreteType);
);

// -- or --

container.RegisterType(typeof(MyService<>), typeof(IService<>));

// Resolve the generic service
var service = container.Resolve<IService<string>>();
```

## Lifetimes

Every registration has an explicit lifetime:

* `Lifetime.Transient` (default): a new instance is created for each resolution.
* `Lifetime.Singleton`: a single instance is created on first resolution and shared. The creation is atomic, so concurrent resolutions never create two instances (this includes registrations made with a provider or an expression). Generic registrations get one instance per closed type.

```csharp
container.RegisterType<MyService, IService>(Lifetime.Singleton);
container.RegisterProvider<IOther>((t, o) => new Other(), Lifetime.Singleton);
container.RegisterExpression<IThird>(() => new Third(Arg.Of<IService>()), Lifetime.Singleton);
```

The `lazy: true` parameter of the existing methods is still supported, it is the same as `Lifetime.Singleton`.

## Disposal

`TypeContainer` implements `IDisposable` and `IAsyncDisposable`. It owns:

* the singletons it created (including singletons created by a provider or an expression),
* the instances registered as owned: `container.RegisterInstance(new MyService(), owned: true)`.

When the container is disposed, those instances are disposed in the **reverse order of their creation** (so a service is disposed before its dependencies). `DisposeAsync` prefers `IAsyncDisposable` to `IDisposable`, `Dispose` prefers `IDisposable` (an `IAsyncDisposable`-only service is waited on a thread-pool thread). Every instance is disposed even if one throws, the failures are then rethrown (as an `AggregateException` when there are several).

Transient instances are never tracked and an instance registered without `owned: true` is never disposed by the container (you keep its ownership).

Once disposed, any resolution or registration throws an `ObjectDisposedException`.

```csharp
await using var container = new TypeContainer();
container.RegisterType<MyService>(Lifetime.Singleton);

container.Resolve<MyService>();
// MyService is disposed with the container
```

Custom containers can take part in this by implementing `IDisposalTracker`.

## Inspecting what a service requires

`GetConstruction` tells what a registered service needs **without building it**. For a registration by type it applies the rule of the resolution: constructors are ordered by complexity and the first one whose parameters can all be injected is chosen.

```csharp
container.RegisterType<MyService, IService>();

var info = container.GetConstruction<IService>();
// info.ImplementationType = MyService
// info.ParameterTypes     = the types of the constructor that Resolve would call
// info.IsSatisfied        = all of them can be injected
```

* A registration by provider (factory) or by instance is **opaque**: `info.IsOpaque` is true and nothing is known about its dependencies.
* A registration by expression gives the dependencies declared with `Arg.Of<T>()`.
* The result is `null` when nothing is registered for the service (a concrete type is described only with `ResolveOptions.AutoResolve`).
* When a dependency is not registered yet but will be, declare it with the `isAvailable` parameter so it is considered injectable. With missing dependencies `IsSatisfied` is false and `Constructor` is the most complete constructor.
* `IEnumerable<T>`, arrays and other built-in resolutions are not described.

This allows to walk the dependency graph transitively: call `GetConstruction` for each type of `ParameterTypes`.

## Resolution

You can resolve a service by calling `Resolve` method...

```csharp
container.Resolve<IService>();
```

... and invoke a method with dependency injection.

```csharp
public class MyClass
{
    public void MyMethod(IService service)
    {
        // Do something
    }
}

var instance = new MyClass();
container.Invoke(typeof(MyClass).GetMethod("MyMethod"), instance);
```

If you want to check if a service is resolvable before you can use `TryResolve` and `TryInvoke`.

**Example:**
```csharp
if (container.TryResolve<IService>(ResolveOptions.Default, out var service))
{
    // Do something
}
```

All those methods are also available for asynchronous resolution.

**Example:**
```csharp
public class MyClass2
{
    public MyClass2(MyClass1 myClass1)
    {
        // Do something
    }
}

container.RegisterProvider(async (t, o) => await MyClass1.CreateAsync());
container.RegisterType<MyClass2>();

var myClass2 = await container.ResolveAsync<MyClass2>();
```

You can also use `IsRegistered`, `IsResolvable` and `IsInvokable`.
