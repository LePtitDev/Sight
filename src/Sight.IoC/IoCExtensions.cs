using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading.Tasks;
using Sight.IoC.Internal;

namespace Sight.IoC;

/// <summary>
/// Extension methods for <see cref="ITypeResolver"/>, <see cref="ITypeRegistrar"/> and <see cref="ITypeContainer"/>
/// </summary>
public static class IoCExtensions
{
    /// <summary>
    /// Initialize a <see cref="ITypeResolver"/> with from container
    /// </summary>
    public static ITypeResolver AsReadOnly(this ITypeContainer container)
    {
        return new TypeResolver(new TypeResolver.CreateOptions(() => container.Registrations)
        {
            SyncRoot = container.SyncRoot,
            Predicate = container.Predicate,
            Fallback = container.Fallback
        });
    }

    /// <summary>
    /// Initialize a <see cref="ITypeResolver"/> with an immutable copy of registrations from input resolver
    /// </summary>
    public static ITypeResolver AsImmutable(this ITypeResolver resolver)
    {
        var registrations = SafeGetRegistrations(resolver);
        return new TypeResolver(new TypeResolver.CreateOptions(registrations)
        {
            Predicate = resolver.Predicate,
            Fallback = resolver.Fallback
        });
    }

    /// <summary>
    /// Indicates if a typed service is registered in the resolver
    /// </summary>
    public static bool IsRegistered(this ITypeResolver typeResolver, Type type, string? name)
    {
        return typeResolver.IsRegistered(new RegistrationId(type) { Name = name });
    }

    /// <inheritdoc cref="IsRegistered"/>
    public static bool IsRegistered<T>(this ITypeResolver typeResolver, string? name = null)
    {
        return IsRegistered(typeResolver, typeof(T), name);
    }

    /// <summary>
    /// Indicates if a service is resolvable
    /// </summary>
    /// <exception cref="IoCException"/>
    public static bool IsResolvable(this ITypeResolver typeResolver, RegistrationId identifier, ResolveOptions? resolveOptions = null)
    {
        return typeResolver.TryResolveActivator(identifier, resolveOptions ?? ResolveOptions.Default, out _);
    }

    /// <inheritdoc cref="IsResolvable(ITypeResolver,RegistrationId,ResolveOptions?)"/>
    public static bool IsResolvable(this ITypeResolver typeResolver, Type type, string? name = null, ResolveOptions? resolveOptions = null)
    {
        return IsResolvable(typeResolver, new RegistrationId(type) { Name = name }, resolveOptions ?? ResolveOptions.Default);
    }

    /// <inheritdoc cref="IsResolvable(ITypeResolver,RegistrationId,ResolveOptions)"/>
    public static bool IsResolvable<T>(this ITypeResolver typeResolver, string? name = null, ResolveOptions? resolveOptions = null)
    {
        return IsResolvable(typeResolver, typeof(T), name, resolveOptions ?? ResolveOptions.Default);
    }

    /// <summary>
    /// Indicates if a method is invokable with dependency injection
    /// </summary>
    /// <exception cref="IoCException"/>
    public static bool IsInvokable(this ITypeResolver typeResolver, MethodInfo method, object? instance, ResolveOptions? resolveOptions = null)
    {
        return typeResolver.TryResolveInvoker(method, instance, resolveOptions ?? ResolveOptions.Default, out _);
    }

    /// <inheritdoc cref="IsInvokable(ITypeResolver,MethodInfo,object?,ResolveOptions?)"/>
    public static bool IsInvokable(this ITypeResolver typeResolver, MethodInfo method, ResolveOptions? resolveOptions = null)
    {
        return IsInvokable(typeResolver, method, null, resolveOptions);
    }

    /// <inheritdoc cref="ITypeResolver.TryResolveActivator"/>
    public static bool TryResolveActivator(this ITypeResolver typeResolver, Type type, ResolveOptions resolveOptions, [NotNullWhen(true)] out Func<object>? activator)
    {
        return typeResolver.TryResolveActivator(new RegistrationId(type), resolveOptions, out activator);
    }

    /// <inheritdoc cref="ITypeResolver.TryResolveActivator"/>
    public static bool TryResolveActivator<T>(this ITypeResolver typeResolver, ResolveOptions resolveOptions, [NotNullWhen(true)] out Func<object>? activator)
    {
        return TryResolveActivator(typeResolver, typeof(T), resolveOptions, out activator);
    }

    /// <inheritdoc cref="ITypeResolver.TryResolveInvoker"/>
    public static bool TryResolveInvoker(this ITypeResolver typeResolver, MethodInfo method, ResolveOptions resolveOptions, [NotNullWhen(true)] out Func<object?>? invoke)
    {
        return typeResolver.TryResolveInvoker(method, null, resolveOptions, out invoke);
    }

    /// <inheritdoc cref="ITypeResolver.TryResolveInvoker"/>
    public static bool TryResolveInvoker(this ITypeResolver typeResolver, Delegate method, ResolveOptions resolveOptions, [NotNullWhen(true)] out Func<object?>? invoke)
    {
        return typeResolver.TryResolveInvoker(method.Method, method.Target, resolveOptions, out invoke);
    }

    /// <summary>
    /// Try to initialize a new instance of the registration
    /// </summary>
    /// <exception cref="IoCException"/>
    public static bool TryResolve(this ITypeResolver typeResolver, RegistrationId identifier, ResolveOptions resolveOptions, [NotNullWhen(true)] out object? instance)
    {
        if (typeResolver.TryResolveActivator(identifier, resolveOptions, out var activator))
        {
            instance = activator();
            return true;
        }

        instance = null;
        return false;
    }

    /// <inheritdoc cref="TryResolve(ITypeResolver,RegistrationId,ResolveOptions,out object?)"/>
    public static bool TryResolve(this ITypeResolver typeResolver, Type type, ResolveOptions resolveOptions, [NotNullWhen(true)] out object? instance)
    {
        return TryResolve(typeResolver, new RegistrationId(type), resolveOptions, out instance);
    }

    /// <inheritdoc cref="TryResolve(ITypeResolver,RegistrationId,ResolveOptions,out object?)"/>
    public static bool TryResolve<T>(this ITypeResolver typeResolver, ResolveOptions resolveOptions, [NotNullWhen(true)] out T? instance)
    {
        if (TryResolve(typeResolver, typeof(T), resolveOptions, out var i))
        {
            instance = (T)i;
            return true;
        }

        instance = default;
        return false;
    }

    /// <summary>
    /// Try to invoke a method with dependency injection
    /// </summary>
    /// <exception cref="IoCException"/>
    public static bool TryInvoke(this ITypeResolver typeResolver, MethodInfo method, object? instance, ResolveOptions resolveOptions, out object? returnValue)
    {
        if (typeResolver.TryResolveInvoker(method, instance, resolveOptions, out var invoker))
        {
            returnValue = invoker();
            return true;
        }

        returnValue = null;
        return false;
    }

    /// <inheritdoc cref="TryInvoke(ITypeResolver,MethodInfo,object?,ResolveOptions,out object?)"/>
    public static bool TryInvoke(this ITypeResolver typeResolver, MethodInfo method, ResolveOptions resolveOptions, out object? returnValue)
    {
        return TryInvoke(typeResolver, method, null, resolveOptions, out returnValue);
    }

    /// <inheritdoc cref="TryInvoke(ITypeResolver,MethodInfo,object?,ResolveOptions,out object?)"/>
    public static bool TryInvoke(this ITypeResolver typeResolver, Delegate method, ResolveOptions resolveOptions, out object? returnValue)
    {
        return TryInvoke(typeResolver, method.Method, method.Target, resolveOptions, out returnValue);
    }

    /// <summary>
    /// Resolve a typed service
    /// </summary>
    /// <exception cref="IoCException"/>
    public static object? Resolve(this ITypeResolver typeResolver, RegistrationId identifier, ResolveOptions? resolveOptions = null)
    {
        resolveOptions ??= ResolveOptions.Default;
        if (typeResolver.TryResolveActivator(identifier, resolveOptions, out var activator))
            return activator();

        if (resolveOptions.IsOptional)
            return null;

        throw new IoCException(ResolveDiagnostics.BuildMessage($"Cannot resolve {ResolveDiagnostics.Describe(identifier)}", () => ResolveDiagnostics.ExplainIdentifier(typeResolver, identifier, resolveOptions)));
    }

    /// <inheritdoc cref="Resolve(ITypeResolver,RegistrationId,ResolveOptions?)"/>
    public static object? Resolve(this ITypeResolver typeResolver, Type type, string? name = null, ResolveOptions? resolveOptions = null)
    {
        return typeResolver.Resolve(new RegistrationId(type) { Name = name }, resolveOptions ?? ResolveOptions.Default);
    }

    /// <inheritdoc cref="Resolve(ITypeResolver,RegistrationId,ResolveOptions?)"/>
    public static T? Resolve<T>(this ITypeResolver typeResolver, string? name = null, ResolveOptions? resolveOptions = null) where T : notnull
    {
        return (T?)Resolve(typeResolver, typeof(T), name, resolveOptions);
    }

    /// <summary>
    /// Resolve a typed service as async
    /// </summary>
    public static async Task<object?> ResolveAsync(this ITypeResolver resolver, RegistrationId identifier, ResolveOptions? resolveOptions = null)
    {
        resolveOptions ??= ResolveOptions.Default;
        resolveOptions.IsAsync = true;

        identifier = new RegistrationId(AsyncHelpers.GetTaskType(identifier.Type))
        {
            Name = identifier.Name
        };

        var task = (Task?)resolver.Resolve(identifier, resolveOptions);
        if (task == null)
            return Task.FromResult((object?)null);

        await task.ConfigureAwait(false);
        return AsyncHelpers.GetTaskResult(task);
    }

    /// <inheritdoc cref="ResolveAsync(ITypeResolver,RegistrationId,ResolveOptions?)"/>
    public static Task<object?> ResolveAsync(this ITypeResolver typeResolver, Type type, string? name = null, ResolveOptions? resolveOptions = null)
    {
        return typeResolver.ResolveAsync(new RegistrationId(type) { Name = name }, resolveOptions ?? ResolveOptions.Default);
    }

    /// <inheritdoc cref="ResolveAsync(ITypeResolver,RegistrationId,ResolveOptions?)"/>
    public static async Task<T?> ResolveAsync<T>(this ITypeResolver typeResolver, string? name = null, ResolveOptions? resolveOptions = null) where T : notnull
    {
        return (T?)await ResolveAsync(typeResolver, typeof(T), name, resolveOptions).ConfigureAwait(false);
    }

    /// <summary>
    /// Invoke a method with dependency injection
    /// </summary>
    /// <exception cref="IoCException"></exception>
    public static object? Invoke(this ITypeResolver typeResolver, MethodInfo method, object? instance, ResolveOptions? resolveOptions = null)
    {
        if (!typeResolver.TryResolveInvoker(method, instance, resolveOptions ?? ResolveOptions.Default, out var invoker))
            throw new IoCException(ResolveDiagnostics.BuildMessage($"Cannot invoke '{method}'", () => ResolveDiagnostics.ExplainMethod(typeResolver, method, resolveOptions ?? ResolveOptions.Default)));

        return invoker();
    }

    /// <inheritdoc cref="Invoke(ITypeResolver,MethodInfo,object?,ResolveOptions?)"/>
    public static object? Invoke(this ITypeResolver typeResolver, MethodInfo method, ResolveOptions? resolveOptions = null)
    {
        return Invoke(typeResolver, method, null, resolveOptions);
    }

    /// <inheritdoc cref="Invoke(ITypeResolver,MethodInfo,object?,ResolveOptions?)"/>
    public static object? Invoke(this ITypeResolver typeResolver, Delegate method, ResolveOptions? resolveOptions = null)
    {
        return Invoke(typeResolver, method.Method, method.Target, resolveOptions);
    }

    /// <summary>
    /// Invoke an async method with dependency injection
    /// </summary>
    /// <exception cref="IoCException"></exception>
    public static Task<object?> InvokeAsync(this ITypeResolver typeResolver, MethodInfo method, object? instance, ResolveOptions? resolveOptions = null)
    {
        resolveOptions ??= ResolveOptions.Default;
        resolveOptions.IsAsync = true;

        if (!typeResolver.TryResolveInvoker(method, instance, resolveOptions, out var invoker))
            throw new IoCException(ResolveDiagnostics.BuildMessage($"Cannot invoke '{method}'", () => ResolveDiagnostics.ExplainMethod(typeResolver, method, resolveOptions ?? ResolveOptions.Default)));

        return (Task<object?>)invoker()!;
    }

    /// <inheritdoc cref="InvokeAsync(ITypeResolver,MethodInfo,object?,ResolveOptions?)"/>
    public static Task<object?> InvokeAsync(this ITypeResolver typeResolver, MethodInfo method, ResolveOptions? resolveOptions = null)
    {
        return InvokeAsync(typeResolver, method, null, resolveOptions);
    }

    /// <inheritdoc cref="InvokeAsync(ITypeResolver,MethodInfo,object?,ResolveOptions?)"/>
    public static Task<object?> InvokeAsync(this ITypeResolver typeResolver, Delegate method, ResolveOptions? resolveOptions = null)
    {
        return InvokeAsync(typeResolver, method.Method, method.Target, resolveOptions);
    }

    /// <summary>
    /// Register a service resolver
    /// </summary>
    /// <remarks>A lazy registration is a singleton (see <see cref="Lifetime.Singleton"/>), otherwise the service is transient</remarks>
    /// <exception cref="IoCException"/>
    public static void RegisterType(this ITypeContainer typeContainer, Type type, Type? asType = null, string? name = null, bool lazy = false)
    {
        RegisterType(typeContainer, type, new[] { asType ?? type }, ToLifetime(lazy), name);
    }

    /// <inheritdoc cref="RegisterType(ITypeContainer,Type,Type?,string?,bool)"/>
    public static void RegisterType(this ITypeContainer typeContainer, Type type, Type[] asTypes, string? name = null, bool lazy = false)
    {
        RegisterType(typeContainer, type, asTypes, ToLifetime(lazy), name);
    }

    /// <summary>
    /// Register a service resolver with an explicit lifetime
    /// </summary>
    /// <exception cref="IoCException"/>
    public static void RegisterType(this ITypeContainer typeContainer, Type type, Type? asType, Lifetime lifetime, string? name = null)
    {
        RegisterType(typeContainer, type, new[] { asType ?? type }, lifetime, name);
    }

    /// <inheritdoc cref="RegisterType(ITypeContainer,Type,Type?,Lifetime,string?)"/>
    public static void RegisterType(this ITypeContainer typeContainer, Type type, Type[] asTypes, Lifetime lifetime, string? name = null)
    {
        if (type.IsAbstract)
            throw new IoCException($"Cannot register abstract type '{type}'");

        foreach (var asType in asTypes)
        {
            if (type == asType)
                continue;

            if (asType.IsGenericTypeDefinition)
            {
                if (!type.IsGenericTypeDefinition)
                    throw new IoCException($"Type '{type}' cannot be registered as generic type '{asType}'");

                if ((type.BaseType == null || !type.BaseType.IsGenericType || type.BaseType.GetGenericTypeDefinition() != asType) && type.GetInterfaces().Where(x => x.IsGenericType).All(x => x.GetGenericTypeDefinition() != asType))
                    throw new IoCException($"Type '{asType}' is not assignable from '{type}'");
            }
            else
            {
                if (type.IsGenericTypeDefinition)
                    throw new IoCException($"Generic type '{type}' cannot be registered as type '{asType}'");

                if (!asType.IsAssignableFrom(type))
                    throw new IoCException($"'{asType}' is not assignable from '{type}'");
            }
        }

        var cache = lifetime == Lifetime.Singleton ? new SingletonCache() : null;
        var tracker = typeContainer as IDisposalTracker;
        Func<Type, Type> typeResolver = type.IsGenericTypeDefinition ? baseType => type.MakeGenericType(baseType.GetGenericArguments()) : _ => type;

        typeContainer.Register(new Registration(asTypes, ResolveDelegate, name, ResolvePredicate)
        {
            ImplementationTypeResolver = typeResolver,
            Explainer = (t, options, stack) => ResolveDiagnostics.ExplainAutoCreate(typeContainer, typeResolver(t), options, stack)
        });

        bool ResolvePredicate(Type t, ResolveOptions options)
        {
            var resolvedType = typeResolver(t);
            return (cache != null && cache.Contains(resolvedType)) || TypeResolver.TryCreateActivator(typeContainer, resolvedType, options, out _);
        }

        object ResolveDelegate(Type t, ResolveOptions options)
        {
            var resolvedType = typeResolver(t);
            if (cache == null)
                return Create(resolvedType, options);

            DisposalHelpers.ThrowIfDisposed(tracker);
            return cache.GetOrCreate(resolvedType, () =>
            {
                var instance = Create(resolvedType, options);
                DisposalHelpers.TrackCreated(tracker, instance);
                return instance;
            });
        }

        object Create(Type resolvedType, ResolveOptions options)
        {
            return TypeResolver.TryCreateActivator(typeContainer, resolvedType, options, out var activator)
                ? activator()
                : throw new IoCException(ResolveDiagnostics.BuildMessage($"Cannot auto resolve '{ResolveDiagnostics.GetTypeName(resolvedType)}'", () => ResolveDiagnostics.ExplainAutoCreate(typeContainer, resolvedType, options)));
        }
    }

    /// <inheritdoc cref="RegisterType(ITypeContainer,Type,Type?,string?,bool)"/>
    public static void RegisterType<T>(this ITypeContainer typeContainer, string? name = null, bool lazy = false)
    {
        RegisterType(typeContainer, typeof(T), (Type?)null, name, lazy);
    }

    /// <inheritdoc cref="RegisterType(ITypeContainer,Type,Type?,string?,bool)"/>
    public static void RegisterType<T, TBase>(this ITypeContainer typeContainer, string? name = null, bool lazy = false) where T : TBase
    {
        RegisterType(typeContainer, typeof(T), typeof(TBase), name, lazy);
    }

    /// <inheritdoc cref="RegisterType(ITypeContainer,Type,Type?,Lifetime,string?)"/>
    public static void RegisterType<T>(this ITypeContainer typeContainer, Lifetime lifetime, string? name = null)
    {
        RegisterType(typeContainer, typeof(T), (Type?)null, lifetime, name);
    }

    /// <inheritdoc cref="RegisterType(ITypeContainer,Type,Type?,Lifetime,string?)"/>
    public static void RegisterType<T, TBase>(this ITypeContainer typeContainer, Lifetime lifetime, string? name = null) where T : TBase
    {
        RegisterType(typeContainer, typeof(T), typeof(TBase), lifetime, name);
    }

    /// <summary>
    /// Register a service resolver
    /// </summary>
    /// <remarks>A lazy registration is a singleton (see <see cref="Lifetime.Singleton"/>), otherwise the service is transient</remarks>
    public static void RegisterProvider(this ITypeRegistrar typeRegistrar, Type type, ResolveDelegate resolver, string? name = null, bool lazy = false)
    {
        RegisterProvider(typeRegistrar, type, resolver, ToLifetime(lazy), name);
    }

    /// <inheritdoc cref="RegisterProvider(ITypeRegistrar,Type,ResolveDelegate,string?,bool)"/>
    public static void RegisterProvider<T>(this ITypeRegistrar typeRegistrar, ResolveDelegate<T> resolver, string? name = null, bool lazy = false) where T : notnull
    {
        RegisterProvider(typeRegistrar, typeof(T), (t, o) => resolver(t, o), ToLifetime(lazy), name);
    }

    /// <summary>
    /// Register a service resolver with an explicit lifetime
    /// </summary>
    public static void RegisterProvider(this ITypeRegistrar typeRegistrar, Type type, ResolveDelegate resolver, Lifetime lifetime, string? name = null)
    {
        typeRegistrar.Register(new Registration(type, Singleton(typeRegistrar, type, resolver, lifetime), name));
    }

    /// <inheritdoc cref="RegisterProvider(ITypeRegistrar,Type,ResolveDelegate,Lifetime,string?)"/>
    public static void RegisterProvider<T>(this ITypeRegistrar typeRegistrar, ResolveDelegate<T> resolver, Lifetime lifetime, string? name = null) where T : notnull
    {
        RegisterProvider(typeRegistrar, typeof(T), (t, o) => resolver(t, o), lifetime, name);
    }

    /// <summary>
    /// Register a service created by an expression. Dependencies are declared with <see cref="Arg.Of{T}"/> and resolved from the container
    /// </summary>
    /// <remarks>A lazy registration is a singleton (see <see cref="Lifetime.Singleton"/>), otherwise the service is transient</remarks>
    /// <example>
    /// <code>container.RegisterExpression&lt;IService&gt;(() => new MyService(Arg.Of&lt;IDependency&gt;()));</code>
    /// </example>
    /// <exception cref="IoCException"/>
    public static void RegisterExpression<T>(this ITypeContainer typeContainer, Expression<Func<T>> expression, string? name = null, bool lazy = false) where T : notnull
    {
        RegisterExpression(typeContainer, expression, ToLifetime(lazy), name);
    }

    /// <summary>
    /// Register a service created by an expression with an explicit lifetime
    /// </summary>
    /// <exception cref="IoCException"/>
    public static void RegisterExpression<T>(this ITypeContainer typeContainer, Expression<Func<T>> expression, Lifetime lifetime, string? name = null) where T : notnull
    {
        var (factory, dependencies) = ExpressionHelpers.Compile(expression);

        // Dependencies are resolved like constructor parameters, so auto wiring applies to them
        static ResolveOptions GetDependencyOptions(ResolveOptions options) => new ResolveOptions { AutoResolve = options.AutoWiring, AutoWiring = options.AutoWiring };

        ResolveDelegate resolver = (_, options) =>
        {
            var dependencyOptions = GetDependencyOptions(options);
            var args = new object?[dependencies.Length];
            for (var i = 0; i < args.Length; i++)
            {
                args[i] = typeContainer.Resolve(dependencies[i], dependencyOptions);
            }

            return factory(args);
        };

        typeContainer.Register(new Registration(typeof(T), Singleton(typeContainer, typeof(T), resolver, lifetime), name, (_, options) =>
        {
            var dependencyOptions = GetDependencyOptions(options);
            return dependencies.All(x => typeContainer.IsResolvable(x, dependencyOptions));
        })
        {
            DeclaredDependencies = dependencies,
            Explainer = (_, options, stack) =>
            {
                var dependencyOptions = GetDependencyOptions(options);
                return dependencies
                    .Where(x => !typeContainer.IsResolvable(x, dependencyOptions))
                    .Select(x => new ResolveFailure($"Dependency {ResolveDiagnostics.Describe(x)} cannot be resolved", ResolveDiagnostics.ExplainIdentifier(typeContainer, x, dependencyOptions)))
                    .ToArray();
            }
        });
    }

    /// <summary>
    /// Register a service instance
    /// </summary>
    /// <exception cref="IoCException"/>
    public static void RegisterInstance(this ITypeRegistrar typeRegistrar, Type type, object value, string? name = null)
    {
        if (!type.IsInstanceOfType(value))
            throw new IoCException($"Value is not instance of type '{type}' (Current: {value})");

        RegisterProvider(typeRegistrar, type, (_, _) => value, name);
    }

    /// <inheritdoc cref="RegisterInstance(ITypeRegistrar,Type,object,string?)"/>
    public static void RegisterInstance<T>(this ITypeRegistrar typeRegistrar, T value, string? name = null) where T : notnull
    {
        RegisterInstance(typeRegistrar, typeof(T), value, name);
    }

    /// <summary>
    /// Register a service instance and indicates if the container owns it.
    /// An owned instance is disposed with the container, in the reverse order of creation. An instance that is not owned is never disposed by the container
    /// </summary>
    /// <exception cref="IoCException">The instance is owned but the registrar cannot own instances (see <see cref="IDisposalTracker"/>)</exception>
    public static void RegisterInstance(this ITypeRegistrar typeRegistrar, Type type, object value, bool owned, string? name = null)
    {
        if (!type.IsInstanceOfType(value))
            throw new IoCException($"Value is not instance of type '{type}' (Current: {value})");

        if (owned)
        {
            if (typeRegistrar is not IDisposalTracker tracker)
                throw new IoCException($"The registrar '{typeRegistrar.GetType()}' cannot own instances, it does not implement {nameof(IDisposalTracker)}");

            tracker.Track(value);
        }

        RegisterProvider(typeRegistrar, type, (_, _) => value, name);
    }

    /// <inheritdoc cref="RegisterInstance(ITypeRegistrar,Type,object,bool,string?)"/>
    public static void RegisterInstance<T>(this ITypeRegistrar typeRegistrar, T value, bool owned, string? name = null) where T : notnull
    {
        RegisterInstance(typeRegistrar, typeof(T), value, owned, name);
    }

    private static Lifetime ToLifetime(bool lazy)
    {
        return lazy ? Lifetime.Singleton : Lifetime.Transient;
    }

    /// <summary>
    /// Wrap a resolver so a singleton is created only once (per resolved type for generic registrations), even with concurrent resolutions
    /// </summary>
    private static ResolveDelegate Singleton(ITypeRegistrar registrar, Type registeredType, ResolveDelegate resolver, Lifetime lifetime)
    {
        if (lifetime != Lifetime.Singleton)
            return resolver;

        var cache = new SingletonCache();
        var tracker = registrar as IDisposalTracker;
        return (t, o) =>
        {
            DisposalHelpers.ThrowIfDisposed(tracker);
            return cache.GetOrCreate(registeredType.IsGenericTypeDefinition ? t : registeredType, () =>
            {
                var instance = resolver(t, o);
                DisposalHelpers.TrackCreated(tracker, instance);
                return instance;
            });
        };
    }

    /// <summary>
    /// Get what the service registered for <paramref name="identifier"/> requires, without building it. It applies the rule of the resolution:
    /// for a registration by type, the constructor is the one that <c>Resolve</c> would call (the most complete constructor whose parameters can all be injected),
    /// so <see cref="ConstructionInfo.ParameterTypes"/> are the services it requires.
    /// <list type="bullet">
    /// <item><description>A registration by provider (factory) or by instance is <see cref="ConstructionInfo.IsOpaque"/></description></item>
    /// <item><description>A registration by expression gives the dependencies declared with <see cref="Arg.Of{T}"/></description></item>
    /// <item><description>Like the resolution, the last registration wins, but its predicate is ignored: the service is described even if its dependencies cannot be resolved (<see cref="ConstructionInfo.IsSatisfied"/> is then false)</description></item>
    /// <item><description>When no registration exists, a concrete type is described only if <see cref="ResolveOptions.AutoResolve"/> is set</description></item>
    /// </list>
    /// </summary>
    /// <param name="typeResolver">Resolver that holds the registrations</param>
    /// <param name="identifier">Service to describe</param>
    /// <param name="resolveOptions">Resolution options (they influence the choice of the constructor like they do for a resolution)</param>
    /// <param name="isAvailable">Services that are not registered yet but will be (for example provided later): they are considered injectable</param>
    /// <returns>The description, or null when the service is not registered (or cannot be built)</returns>
    /// <exception cref="IoCException"/>
    public static ConstructionInfo? GetConstruction(this ITypeResolver typeResolver, RegistrationId identifier, ResolveOptions? resolveOptions = null, Func<RegistrationId, bool>? isAvailable = null)
    {
        resolveOptions ??= ResolveOptions.Default;
        var registrations = typeResolver.SafeGetRegistrations();
        var type = identifier.Type;

        Registration? registration = null;
        if (!resolveOptions.NewInstance)
        {
            registration = registrations.LastOrDefault(x => TypeResolver.IsRegistrationFor(typeResolver, x, identifier));
            if (registration == null && type.IsConstructedGenericType)
            {
                var genericIdentifier = new RegistrationId(type.GetGenericTypeDefinition()) { Name = identifier.Name };
                registration = registrations.LastOrDefault(x => TypeResolver.IsRegistrationFor(typeResolver, x, genericIdentifier));
            }
        }

        if (registration == null)
        {
            return resolveOptions.AutoResolve || resolveOptions.NewInstance ? DescribeType(typeResolver, type, resolveOptions, isAvailable) : null;
        }

        if (registration.ImplementationTypeResolver != null)
            return DescribeType(typeResolver, registration.ImplementationTypeResolver(type), resolveOptions, isAvailable);

        if (registration.DeclaredDependencies != null)
        {
            var dependencyOptions = new ResolveOptions { AutoResolve = resolveOptions.AutoWiring, AutoWiring = resolveOptions.AutoWiring };
            var satisfied = registration.DeclaredDependencies.All(x => typeResolver.IsResolvable(x, dependencyOptions) || isAvailable?.Invoke(x) == true);
            return new ConstructionInfo(null, null, registration.DeclaredDependencies, satisfied);
        }

        return ConstructionInfo.Opaque;

        static ConstructionInfo? DescribeType(ITypeResolver typeResolver, Type type, ResolveOptions resolveOptions, Func<RegistrationId, bool>? isAvailable)
        {
            if (!TypeResolver.TrySelectConstructor(typeResolver, type, resolveOptions, isAvailable, out var constructor, out var isSatisfied))
                return null;

            var dependencies = constructor!.GetParameters().Select(x => new RegistrationId(x.ParameterType)).ToArray();
            return new ConstructionInfo(type, constructor, dependencies, isSatisfied);
        }
    }

    /// <inheritdoc cref="GetConstruction(ITypeResolver,RegistrationId,ResolveOptions?,Func{RegistrationId,bool}?)"/>
    public static ConstructionInfo? GetConstruction(this ITypeResolver typeResolver, Type type, string? name = null, ResolveOptions? resolveOptions = null, Func<RegistrationId, bool>? isAvailable = null)
    {
        return GetConstruction(typeResolver, new RegistrationId(type) { Name = name }, resolveOptions, isAvailable);
    }

    /// <inheritdoc cref="GetConstruction(ITypeResolver,RegistrationId,ResolveOptions?,Func{RegistrationId,bool}?)"/>
    public static ConstructionInfo? GetConstruction<T>(this ITypeResolver typeResolver, string? name = null, ResolveOptions? resolveOptions = null, Func<RegistrationId, bool>? isAvailable = null)
    {
        return GetConstruction(typeResolver, typeof(T), name, resolveOptions, isAvailable);
    }

    /// <summary>
    /// Get a copy of registrations by locking collection if required
    /// </summary>
    public static IReadOnlyList<Registration> SafeGetRegistrations(this ITypeResolver resolver)
    {
        IReadOnlyList<Registration> registrations;
        if (resolver.SyncRoot == null)
        {
            registrations = GetRegistrations(resolver);
        }
        else
        {
            lock (resolver.SyncRoot)
            {
                registrations = GetRegistrations(resolver);
            }
        }

        return registrations;

        static IReadOnlyList<Registration> GetRegistrations(ITypeResolver resolver)
        {
            var registrations = resolver.Registrations;
            return registrations is Registration[] or ImmutableArray<Registration> or IImmutableList<Registration> 
                ? (IReadOnlyList<Registration>)registrations
                : registrations.ToArray();
        }
    }
}
