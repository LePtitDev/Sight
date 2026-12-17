using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Threading.Tasks;
using Sight.IoC.Internal;
using Sight.Linq;

namespace Sight.IoC;

/// <summary>
/// Implementation of <see cref="ITypeResolver"/>
/// </summary>
public class TypeResolver : ITypeResolver
{
    private static readonly Type[] ExcludedTypesForAutoResolve =
    {
        typeof(string)
    };

    private readonly Func<IEnumerable<Registration>> _provider;

    /// <summary>
    /// Initialize a new instance of <see cref="TypeResolver"/> class
    /// </summary>
    public TypeResolver(IEnumerable<Registration> registrations)
        : this(new CreateOptions(registrations))
    {
    }

    /// <summary>
    /// Initialize a new instance of <see cref="TypeResolver"/> class
    /// </summary>
    public TypeResolver(Func<IEnumerable<Registration>> registrationsFunc)
        : this(new CreateOptions(registrationsFunc))
    {
    }

    /// <summary>
    /// Initialize a new instance of <see cref="TypeResolver"/> class
    /// </summary>
    public TypeResolver(CreateOptions createOptions)
    {
        _provider = createOptions.Provider;
        Predicate = createOptions.Predicate;
        SyncRoot = createOptions.SyncRoot;
        Fallback = createOptions.Fallback;
    }

    /// <inheritdoc />
    public IEnumerable<Registration> Registrations => _provider();

    /// <inheritdoc />
    public object? SyncRoot { get; }

    /// <inheritdoc />
    public RegistrationPredicate? Predicate { get; }

    /// <inheritdoc />
    public ResolveFallback? Fallback { get; }

    /// <inheritdoc />
    public bool IsRegistered(RegistrationId identifier)
    {
        return EnsureSync(() => Registrations.Any(x => IsRegistrationFor(this, x, identifier)));
    }

    /// <inheritdoc />
    public bool TryResolveActivator(RegistrationId identifier, ResolveOptions resolveOptions, [NotNullWhen(true)] out Func<object>? activator)
    {
        ThrowIfDisposed();
        var type = identifier.Type;
        if (!resolveOptions.NewInstance)
        {
            var dictionary = this.SafeGetRegistrations();
            if (dictionary.TryGetLast(x => IsRegistrationFor(this, x, identifier, resolveOptions), out var item))
            {
                activator = () => ResolveFromProvider(type, resolveOptions, item.Resolver);
                return true;
            }

            if (type.IsConstructedGenericType)
            {
                var genericType = type.GetGenericTypeDefinition();
                var genericIdentifier = new RegistrationId(genericType) { Name = identifier.Name };
                if (dictionary.TryGetLast(x => IsRegistrationFor(this, x, genericIdentifier) && IsRegistrationResolvable(x, identifier, resolveOptions), out var genericItem))
                {
                    activator = () => ResolveFromProvider(type, resolveOptions, genericItem.Resolver);
                    return true;
                }
            }

            if (AsyncHelpers.IsTaskType(type, out var resultType))
            {
                if (TryResolveActivator(new RegistrationId(resultType) { Name = identifier.Name }, new ResolveOptions(resolveOptions) { IsAsync = true }, out var innerActivator))
                {
                    activator = () =>
                    {
                        var instance = innerActivator();
                        return resultType.IsInstanceOfType(instance) ? AsyncHelpers.GetTaskFromResult(resultType, instance) : instance;
                    };

                    return true;
                }

                activator = null;
                return false;
            }

            if (type.IsArray && type.GetArrayRank() == 1)
            {
                activator = () =>
                {
                    var elementType = type.GetElementType();
                    var items = ResolveAll(this, new RegistrationId(elementType!), resolveOptions);
                    var arr = Array.CreateInstance(type.GetElementType()!, items.Count);
                    for (var i = 0; i < items.Count; i++)
                    {
                        arr.SetValue(items[i], i);
                    }

                    return arr;
                };
                return true;
            }

            if (type.IsConstructedGenericType)
            {
                var genericTypes = type.GetGenericArguments();
                if (genericTypes.Length == 1)
                {
                    var listType = typeof(List<>).MakeGenericType(genericTypes);
                    if (type.IsAssignableFrom(listType))
                    {
                        activator = () =>
                        {
                            var elementType = genericTypes[0];
                            var activators = ResolveAll(this, new RegistrationId(elementType), resolveOptions);
                            var list = (IList)Activator.CreateInstance(listType)!;
                            foreach (var value in activators)
                            {
                                list.Add(value);
                            }

                            return list;
                        };

                        return true;
                    }
                }
            }

            if (Fallback != null && Fallback.Predicate(type, resolveOptions))
            {
                activator = () => Fallback.Resolver(type, resolveOptions);
                return true;
            }

            if (!resolveOptions.AutoResolve)
            {
                activator = null;
                return false;
            }
        }

        return TryCreateActivator(this, type, resolveOptions, out activator);
    }

    /// <inheritdoc />
    public bool TryResolveInvoker(MethodInfo method, object? instance, ResolveOptions resolveOptions, [NotNullWhen(true)] out Func<object?>? invoker)
    {
        ThrowIfDisposed();
        if (instance != null && (method.DeclaringType == null || !method.DeclaringType.IsInstanceOfType(instance)))
            throw new IoCException("Instance not assignable to declaring type of method");

        if (instance == null && !method.IsStatic)
            throw new IoCException("Instance not required for not static methods");

        resolveOptions.IsAsync |= typeof(Task).IsAssignableFrom(method.ReturnType);
        return TryCreateInvoker(this, method, resolveOptions, p => method.Invoke(instance, p), out invoker);
    }

    /// <summary>
    /// Called before each resolution, an implementation that can be disposed throws an <see cref="ObjectDisposedException"/> when it is disposed
    /// </summary>
    /// <exception cref="ObjectDisposedException"/>
    protected virtual void ThrowIfDisposed()
    {
    }

    /// <summary>
    /// Ensure to lock collection if needed when calling action
    /// </summary>
    protected void EnsureSync(Action func)
    {
        _ = EnsureSync(() =>
        {
            func();
            return 0;
        });
    }

    /// <summary>
    /// Ensure to lock collection if needed when calling action
    /// </summary>
    protected T EnsureSync<T>(Func<T> func)
    {
        if (SyncRoot == null)
        {
            return func();
        }

        lock (SyncRoot)
        {
            return func();
        }
    }

    private static IReadOnlyList<object> ResolveAll(ITypeResolver typeResolver, RegistrationId identifier, ResolveOptions resolveOptions)
    {
        return typeResolver.SafeGetRegistrations().Where(x => IsRegistrationFor(typeResolver, x, identifier) && (!resolveOptions.IsOptional || IsRegistrationResolvable(x, identifier, resolveOptions))).Select(x => ResolveFromProvider(identifier.Type, resolveOptions, x.Resolver)).ToArray();
    }

    internal static bool IsRegistrationFor(ITypeResolver typeResolver, Registration registration, RegistrationId identifier)
    {
        return typeResolver.Predicate?.Invoke(registration, identifier) ?? registration.Types.Contains(identifier.Type) && (identifier.Name == null || string.Equals(registration.Name, identifier.Name));
    }

    private static bool IsRegistrationFor(ITypeResolver typeResolver, Registration registration, RegistrationId identifier, ResolveOptions resolveOptions)
    {
        var success = IsRegistrationFor(typeResolver, registration, identifier) && IsRegistrationResolvable(registration, identifier, resolveOptions);
        if (success)
            return true;

        if (resolveOptions.IsAsync)
        {
            var asyncIdentifier = new RegistrationId(AsyncHelpers.GetTaskType(identifier.Type))
            {
                Name = identifier.Name
            };

            success = IsRegistrationFor(typeResolver, registration, asyncIdentifier) && IsRegistrationResolvable(registration, asyncIdentifier, resolveOptions);
        }

        return success;
    }

    private static bool IsRegistrationResolvable(Registration registration, RegistrationId identifier, ResolveOptions resolveOptions)
    {
        return registration.Predicate == null || registration.Predicate(identifier.Type, resolveOptions);
    }

    private static object ResolveFromProvider(Type type, ResolveOptions resolveOptions, ResolveDelegate provider)
    {
        var value = provider(type, resolveOptions);
        if (!type.IsInstanceOfType(value) && (!resolveOptions.IsAsync || AsyncHelpers.IsTaskOfType(value, type)))
            throw new IoCException($"Cannot resolve '{type}' from resolve provider");

        return value;
    }

    internal static bool TryCreateActivator(ITypeResolver typeResolver, Type type, ResolveOptions resolveOptions, [NotNullWhen(true)] out Func<object>? activator)
    {
        if (!type.IsClass || type.IsAbstract || type.IsGenericTypeDefinition || type.IsValueType || ExcludedTypesForAutoResolve.Contains(type))
        {
            activator = null;
            return false;
        }

        foreach (var constructor in OrderConstructors(type.GetConstructors(), resolveOptions))
        {
            if (TryCreateInvoker(typeResolver, constructor, resolveOptions, p => constructor.Invoke(p), out activator!))
                return true;
        }

        activator = null;
        return false;
    }

    /// <summary>
    /// Select the constructor that <see cref="TryCreateActivator"/> would call: constructors are ordered by complexity
    /// and the first one whose parameters can all be injected is chosen
    /// </summary>
    internal static bool TrySelectConstructor(ITypeResolver typeResolver, Type type, ResolveOptions resolveOptions, Func<RegistrationId, bool>? isAvailable, out ConstructorInfo? constructor, out bool isSatisfied)
    {
        constructor = null;
        isSatisfied = false;
        if (!type.IsClass || type.IsAbstract || type.IsGenericTypeDefinition || type.IsValueType || ExcludedTypesForAutoResolve.Contains(type))
            return false;

        ConstructorInfo? preferred = null;
        foreach (var candidate in OrderConstructors(type.GetConstructors(), resolveOptions))
        {
            preferred ??= candidate;
            if (candidate.GetParameters().All(p => IsParameterSatisfied(typeResolver, p, resolveOptions, isAvailable)))
            {
                constructor = candidate;
                isSatisfied = true;
                return true;
            }
        }

        constructor = preferred;
        return preferred != null;
    }

    /// <summary>
    /// Same rule as the parameters loop of <see cref="TryCreateInvoker"/>, without building anything
    /// </summary>
    private static bool IsParameterSatisfied(ITypeResolver typeResolver, ParameterInfo parameter, ResolveOptions resolveOptions, Func<RegistrationId, bool>? isAvailable)
    {
        if (resolveOptions.NamedParameters.TryGetValue(parameter.Name!, out var value))
            return IsInstanceOrNull(parameter.ParameterType, value);

        if (resolveOptions.TypedParameters.TryGetValue(parameter.ParameterType, out value))
            return IsInstanceOrNull(parameter.ParameterType, value);

        if (resolveOptions.AdditionalParameters.TryGetLast(x => parameter.ParameterType.IsInstanceOfType(x), out _))
            return true;

        var parameterType = resolveOptions.IsAsync ? AsyncHelpers.GetTaskType(parameter.ParameterType) : parameter.ParameterType;
        var registrationId = new RegistrationId(parameterType);
        return typeResolver.TryResolveActivator(registrationId, CreateParameterOptions(resolveOptions), out _) ||
               isAvailable?.Invoke(registrationId) == true ||
               parameter.DefaultValue != DBNull.Value;

        static bool IsInstanceOrNull(Type type, object? instance)
        {
            return instance == null ? !type.IsValueType : type.IsInstanceOfType(instance);
        }
    }

    // Order constructors by complexity, so we try to inject maximum of services
    private static IEnumerable<ConstructorInfo> OrderConstructors(IReadOnlyCollection<ConstructorInfo> constructors, ResolveOptions resolveOptions)
    {
        if (constructors.Count < 2)
            return constructors;

        return constructors.OrderByDescending(x =>
        {
            var parameters = x.GetParameters();
            if (parameters.Length == 0)
                return 0;

            // Compute a score constructor complexity
            double notDefaultFactor = parameters.Length + 1;
            var abstractFactor = notDefaultFactor * notDefaultFactor;
            var score = parameters.Length +
                   parameters.Count(p => !p.HasDefaultValue) / notDefaultFactor +
                   parameters.Count(p => p.ParameterType.IsAbstract) / abstractFactor;

            // Increase score with corresponding named parameters (high)
            foreach (var parameter in resolveOptions.NamedParameters)
            {
                score += 100 * parameters.Count(p => p.Name == parameter.Key);
            }

            // Increase score with corresponding typed parameters (normal)
            foreach (var parameter in resolveOptions.TypedParameters)
            {
                score += 10 * parameters.Count(p => p.ParameterType == parameter.Key);
            }

            // Increase score with assignable additional parameters (low)
            foreach (var parameter in resolveOptions.AdditionalParameters)
            {
                score += parameters.Count(p => p.ParameterType.IsInstanceOfType(parameter));
            }

            return score;
        });
    }

    internal static ResolveOptions CreateParameterOptions(ResolveOptions resolveOptions)
    {
        return new ResolveOptions
        {
            AutoResolve = resolveOptions.AutoWiring,
            AutoWiring = resolveOptions.AutoWiring,
            IsAsync = resolveOptions.IsAsync
        };
    }

    private static bool TryCreateInvoker(ITypeResolver typeResolver, MethodBase method, ResolveOptions resolveOptions, Func<object?[], object?> invoker, [NotNullWhen(true)] out Func<object?>? activator)
    {
        var parameters = new List<object?>();
        var parameterInfos = method.GetParameters();
        var parameterResolveOptions = CreateParameterOptions(resolveOptions);

        foreach (var parameter in parameterInfos)
        {
            if (resolveOptions.NamedParameters.TryGetValue(parameter.Name!, out var value))
            {
                if (!IsInstanceOrNull(parameter.ParameterType, value))
                {
                    activator = null;
                    return false;
                }

                parameters.Add(resolveOptions.IsAsync ? Task.FromResult(value) : value);
                continue;
            }

            if (resolveOptions.TypedParameters.TryGetValue(parameter.ParameterType, out value))
            {
                if (!IsInstanceOrNull(parameter.ParameterType, value))
                {
                    activator = null;
                    return false;
                }

                parameters.Add(resolveOptions.IsAsync ? Task.FromResult(value) : value);
                continue;
            }

            if (resolveOptions.AdditionalParameters.TryGetLast(x => parameter.ParameterType.IsInstanceOfType(x), out value))
            {
                parameters.Add(resolveOptions.IsAsync ? Task.FromResult(value) : value);
                continue;
            }

            var parameterType = parameter.ParameterType;
            if (resolveOptions.IsAsync)
            {
                parameterType = AsyncHelpers.GetTaskType(parameterType);
            }

            var registrationId = new RegistrationId(parameterType);
            if (typeResolver.TryResolveActivator(registrationId, parameterResolveOptions, out var parameterActivator))
            {
                parameters.Add(parameterActivator);
            }
            else if (parameter.DefaultValue != DBNull.Value)
            {
                parameters.Add(parameter.DefaultValue);
            }
            else
            {
                activator = null;
                return false;
            }
        }

        if (resolveOptions.IsAsync)
        {
            activator = new Func<Task<object?>>(async () =>
            {
                for (var i = 0; i < parameters.Count; i++)
                {
                    if (parameters[i] is Func<object> provider)
                    {
                        parameters[i] = provider();
                    }
                }

                var tasks = parameters.OfType<Task>();
                await Task.WhenAll(tasks).ConfigureAwait(false);

                for (var i = 0; i < parameters.Count; i++)
                {
                    parameters[i] = AsyncHelpers.GetTaskResult(parameters[i]!);
                }

                var value = invoker(parameters.ToArray())!;
                if (value is Task task)
                {
                    await task.ConfigureAwait(false);
                    var taskType = task.GetType();
                    return AsyncHelpers.IsTaskType(taskType) ? AsyncHelpers.GetTaskResult(task) : null;
                }

                return value;
            });
        }
        else
        {
            activator = () =>
            {
                for (var i = 0; i < parameters.Count; i++)
                {
                    if (parameters[i] is Func<object> provider)
                    {
                        parameters[i] = provider();
                    }
                }

                return invoker(parameters.ToArray());
            };
        }

        return true;

        static bool IsInstanceOrNull(Type type, object? instance)
        {
            return instance == null ? !type.IsValueType : type.IsInstanceOfType(instance);
        }
    }

    /// <summary>
    /// Describes initialization options of <see cref="TypeResolver"/>
    /// </summary>
    public class CreateOptions
    {
        /// <summary>
        /// Initialize a new instance of <see cref="CreateOptions"/> class with a registrations collection
        /// </summary>
        public CreateOptions(IEnumerable<Registration> registrations)
            : this(() => registrations)
        {
        }

        /// <summary>
        /// Initialize a new instance of <see cref="CreateOptions"/> class with a registrations provider
        /// </summary>
        public CreateOptions(Func<IEnumerable<Registration>> provider)
        {
            Provider = provider;
        }

        /// <summary>
        /// Provider of registrations
        /// </summary>
        public Func<IEnumerable<Registration>> Provider { get; }

        /// <summary>
        /// Object that can be used to synchronize registration access
        /// </summary>
        public object? SyncRoot { get; set; }

        /// <summary>
        /// Registration predicate for service search
        /// </summary>
        public RegistrationPredicate? Predicate { get; set; }

        /// <summary>
        /// Resolution fallback when no registration found
        /// </summary>
        public ResolveFallback? Fallback { get; set; }
    }
}
