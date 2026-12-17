using System.Threading;
using Sight.IoC.Tests.Models;

namespace Sight.IoC.Tests;

public class ConstructionTests
{
    [Test]
    public void Test_construction_of_type_registration_gives_constructor_parameter_types()
    {
        var container = new TypeContainer();
        container.RegisterType<SimpleClass>();
        container.RegisterType<SimpleClassWithDependency, ISimpleClassWithDependency>(Lifetime.Singleton);

        var info = container.GetConstruction<ISimpleClassWithDependency>();

        Assert.NotNull(info);
        Assert.False(info!.IsOpaque);
        Assert.AreEqual(typeof(SimpleClassWithDependency), info.ImplementationType);
        CollectionAssert.AreEqual(new[] { typeof(SimpleClass) }, info.ParameterTypes);
        Assert.AreEqual(typeof(SimpleClass), info.Dependencies.Single().Type);
        Assert.True(info.IsSatisfied);
    }

    [Test]
    public void Test_construction_does_not_create_instances()
    {
        var container = new TypeContainer();
        container.RegisterType<CountedClass>(Lifetime.Singleton);
        var before = CountedClass.Created;

        container.GetConstruction<CountedClass>();

        Assert.AreEqual(before, CountedClass.Created);
    }

    [Test]
    public void Test_construction_of_generic_registration_is_closed_on_requested_type()
    {
        var container = new TypeContainer();
        container.RegisterType(typeof(GenericClassWithInterface<>), typeof(IGenericClassWithInterface<>));

        var info = container.GetConstruction<IGenericClassWithInterface<string>>();

        Assert.AreEqual(typeof(GenericClassWithInterface<string>), info!.ImplementationType);
    }

    [Test]
    public void Test_factory_and_instance_registrations_are_opaque()
    {
        var container = new TypeContainer();
        container.RegisterProvider<ISimpleClassWithInterface>((_, _) => new SimpleClassWithInterface());
        container.RegisterInstance(new SimpleClass());
        container.RegisterProvider(typeof(ISimpleClassWithDependency), (_, _) => new SimpleClassWithDependency(new SimpleClass()), Lifetime.Singleton);

        foreach (var type in new[] { typeof(ISimpleClassWithInterface), typeof(SimpleClass), typeof(ISimpleClassWithDependency) })
        {
            var info = container.GetConstruction(type);

            Assert.NotNull(info, type.Name);
            Assert.True(info!.IsOpaque, type.Name);
            Assert.IsNull(info.Constructor, type.Name);
            Assert.IsEmpty(info.ParameterTypes, type.Name);
        }
    }

    [Test]
    public void Test_expression_registration_gives_declared_dependencies()
    {
        var container = new TypeContainer();
        container.RegisterType<SimpleClass>();
        container.RegisterExpression<ISimpleClassWithDependency>(() => new SimpleClassWithDependency(Arg.Of<SimpleClass>("named")));

        var info = container.GetConstruction<ISimpleClassWithDependency>();

        Assert.False(info!.IsOpaque);
        CollectionAssert.AreEqual(new[] { typeof(SimpleClass) }, info.ParameterTypes);
        Assert.AreEqual("named", info.Dependencies.Single().Name);
        Assert.False(info.IsSatisfied);
    }

    [Test]
    public void Test_unregistered_service_has_no_construction_unless_auto_resolve()
    {
        var container = new TypeContainer();

        Assert.IsNull(container.GetConstruction<SimpleClassWithDependency>());

        var info = container.GetConstruction<SimpleClassWithDependency>(resolveOptions: new ResolveOptions { AutoResolve = true });
        CollectionAssert.AreEqual(new[] { typeof(SimpleClass) }, info!.ParameterTypes);
        Assert.False(info.IsSatisfied);
    }

    [Test]
    public void Test_last_registration_wins()
    {
        var container = new TypeContainer();
        container.RegisterType<SimpleClassWithSameInterface, ISimpleClassWithInterface>();
        container.RegisterType<SimpleClassWithSameInterfaceAndDependency, ISimpleClassWithInterface>();

        Assert.AreEqual(typeof(SimpleClassWithSameInterfaceAndDependency), container.GetConstruction<ISimpleClassWithInterface>()!.ImplementationType);
    }

    [Test]
    public void Test_unsatisfied_dependencies_are_reported_and_can_be_declared_available()
    {
        var container = new TypeContainer();
        container.RegisterType<SimpleClassWithDependency, ISimpleClassWithDependency>();

        var info = container.GetConstruction<ISimpleClassWithDependency>();
        var withAvailable = container.GetConstruction<ISimpleClassWithDependency>(isAvailable: id => id.Type == typeof(SimpleClass));

        Assert.False(info!.IsSatisfied);
        CollectionAssert.AreEqual(new[] { typeof(SimpleClass) }, info.ParameterTypes);
        Assert.True(withAvailable!.IsSatisfied);
    }

    [Test]
    public void Test_construction_is_consistent_with_resolution_for_the_most_complex_constructor()
    {
        var container = new TypeContainer();
        container.RegisterProvider((_, _) => new SimpleClassWithInterface());
        container.RegisterProvider<ISimpleClassWithInterface>((_, _) => new SimpleClassWithInterface());
        container.RegisterProvider<ISimpleClassWithDependency>((_, _) => new SimpleClassWithDependency(new SimpleClass()));
        container.RegisterProvider<ISimpleClassWithStringDependency>((_, _) => new SimpleClassWithStringDependency(string.Empty));
        container.RegisterProvider<IGenericClassWithInterface<string>>((_, _) => new GenericClassWithInterface<string>());

        AssertConsistentWithResolution(container, new ResolveOptions { AutoResolve = true });
    }

    [Test]
    public void Test_construction_is_consistent_with_resolution_with_less_default_values()
    {
        var container = new TypeContainer();
        container.RegisterProvider((_, _) => new SimpleClassWithInterface());
        container.RegisterProvider<ISimpleClassWithInterface>((_, _) => new SimpleClassWithInterface());
        container.RegisterProvider<ISimpleClassWithDependency>((_, _) => new SimpleClassWithDependency(new SimpleClass()));
        container.RegisterProvider<ISimpleClassWithStringDependency>((_, _) => new SimpleClassWithStringDependency(string.Empty));

        AssertConsistentWithResolution(container, new ResolveOptions { AutoResolve = true });
    }

    [Test]
    public void Test_construction_is_consistent_with_resolution_with_corresponding_resolve_options()
    {
        var container = new TypeContainer();
        container.RegisterProvider((_, _) => new SimpleClassWithInterface());
        container.RegisterProvider<ISimpleClassWithInterface>((_, _) => new SimpleClassWithInterface());
        container.RegisterProvider<ISimpleClassWithStringDependency>((_, _) => new SimpleClassWithStringDependency(string.Empty));

        AssertConsistentWithResolution(container, new ResolveOptions
        {
            AutoResolve = true,
            TypedParameters = { { typeof(ISimpleClassWithDependency), new SimpleClassWithDependency(new SimpleClass()) } }
        });
    }

    [Test]
    public void Test_construction_is_consistent_with_resolution_with_more_interface_services()
    {
        var container = new TypeContainer();
        container.RegisterProvider((_, _) => new SimpleClassWithInterface());
        container.RegisterProvider<ISimpleClassWithStringDependency>((_, _) => new SimpleClassWithStringDependency(string.Empty));

        AssertConsistentWithResolution(container, new ResolveOptions { AutoResolve = true });
    }

    [Test]
    public void Test_construction_is_consistent_with_resolution_of_a_registration_by_type()
    {
        var container = new TypeContainer();
        container.RegisterProvider((_, _) => new SimpleClassWithInterface());
        container.RegisterProvider<ISimpleClassWithStringDependency>((_, _) => new SimpleClassWithStringDependency(string.Empty));
        container.RegisterType<ClassWithMultipleConstructors>(Lifetime.Singleton);

        AssertConsistentWithResolution(container, ResolveOptions.Default);
    }

    private static void AssertConsistentWithResolution(TypeContainer container, ResolveOptions options)
    {
        var info = container.GetConstruction<ClassWithMultipleConstructors>(resolveOptions: options);
        var resolved = container.Resolve<ClassWithMultipleConstructors>(resolveOptions: options)!;

        Assert.NotNull(info);
        Assert.True(info!.IsSatisfied);
        Assert.AreEqual(Describe(info.Constructor!), resolved.UsedConstructor);
        CollectionAssert.AreEqual(info.Constructor!.GetParameters().Select(x => x.ParameterType), info.ParameterTypes);
    }

    // Same format as the UsedConstructor property of ClassWithMultipleConstructors
    private static string Describe(System.Reflection.ConstructorInfo constructor)
    {
        var parameters = constructor.GetParameters().Select(p =>
        {
            var type = p.ParameterType;
            var name = type.IsGenericType ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(x => x == typeof(string) ? "string" : x.Name))}>" : type.Name;
            return $"{name} {p.Name}{(p.HasDefaultValue ? " = null" : string.Empty)}";
        });

        return $"{constructor.DeclaringType!.Name}({string.Join(", ", parameters)})";
    }

    private class CountedClass
    {
        public CountedClass()
        {
            Interlocked.Increment(ref _created);
        }

        private static int _created;

        public static int Created => _created;
    }
}
