using System.Reflection;

namespace Sight.IoC;

/// <summary>
/// Describe how a registered service is built and what it requires, without building it
/// (see <see cref="IoCExtensions.GetConstruction(ITypeResolver,RegistrationId,ResolveOptions?,Func{RegistrationId,bool}?)"/>)
/// </summary>
public sealed class ConstructionInfo
{
    internal ConstructionInfo(Type? implementationType, ConstructorInfo? constructor, IReadOnlyList<RegistrationId> dependencies, bool isSatisfied)
    {
        ImplementationType = implementationType;
        Constructor = constructor;
        Dependencies = dependencies;
        ParameterTypes = dependencies.Select(x => x.Type).ToArray();
        IsSatisfied = isSatisfied;
    }

    private ConstructionInfo()
    {
        IsOpaque = true;
        Dependencies = Array.Empty<RegistrationId>();
        ParameterTypes = Array.Empty<Type>();
    }

    /// <summary>
    /// Description of a service built by a provider (a factory) or registered as an instance: what it requires is unknown
    /// </summary>
    internal static ConstructionInfo Opaque { get; } = new ConstructionInfo();

    /// <summary>
    /// Indicates that how the service is built is unknown (factory or instance), so <see cref="ParameterTypes"/> and <see cref="Dependencies"/> are empty
    /// </summary>
    public bool IsOpaque { get; }

    /// <summary>
    /// Concrete type that is built (null for an opaque service or a service created by an expression)
    /// </summary>
    public Type? ImplementationType { get; }

    /// <summary>
    /// Constructor that the resolution would call (null for an opaque service, a service created by an expression or a type without constructor)
    /// </summary>
    public ConstructorInfo? Constructor { get; }

    /// <summary>
    /// Types of the constructor parameters that the resolution would inject.
    /// For a service created by an expression: types of the dependencies declared with <see cref="Arg.Of{T}"/>
    /// </summary>
    public IReadOnlyList<Type> ParameterTypes { get; }

    /// <summary>
    /// Same as <see cref="ParameterTypes"/> with the service names (only expression dependencies can be named)
    /// </summary>
    public IReadOnlyList<RegistrationId> Dependencies { get; }

    /// <summary>
    /// Indicates if the dependencies can all be provided, otherwise the resolution fails.
    /// When it is false for a type, <see cref="Constructor"/> is the constructor that would be preferred (the most complete one)
    /// </summary>
    public bool IsSatisfied { get; }
}
