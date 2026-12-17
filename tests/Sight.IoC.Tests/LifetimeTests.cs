using System.Threading;
using Sight.IoC.Tests.Models;

namespace Sight.IoC.Tests;

public class LifetimeTests
{
    private const int ConcurrentResolutions = 100;

    [Test]
    public void Test_singleton_type_is_created_once_with_concurrent_resolutions()
    {
        SlowService.Reset();
        var container = new TypeContainer();
        container.RegisterType<SlowService>(Lifetime.Singleton);

        var instances = ResolveConcurrently(() => container.Resolve<SlowService>());

        Assert.AreEqual(1, SlowService.Created, "Created");
        Assert.AreEqual(1, instances.Distinct().Count(), "distinct instances");
    }

    [Test]
    public void Test_singleton_provider_is_created_once_with_concurrent_resolutions()
    {
        var created = 0;
        var container = new TypeContainer();
        container.RegisterProvider(typeof(ISimpleClassWithInterface), (_, _) =>
        {
            Interlocked.Increment(ref created);
            Thread.Sleep(20);
            return new SimpleClassWithInterface();
        }, Lifetime.Singleton);

        var instances = ResolveConcurrently(() => container.Resolve<ISimpleClassWithInterface>());

        Assert.AreEqual(1, created, "created");
        Assert.AreEqual(1, instances.Distinct().Count(), "distinct instances");
    }

    [Test]
    public void Test_singleton_expression_is_created_once_with_concurrent_resolutions()
    {
        SlowService.Reset();
        var container = new TypeContainer();
        container.RegisterExpression(() => new SlowService(), Lifetime.Singleton);

        var instances = ResolveConcurrently(() => container.Resolve<SlowService>());

        Assert.AreEqual(1, SlowService.Created, "Created");
        Assert.AreEqual(1, instances.Distinct().Count(), "distinct instances");
    }

    [Test]
    public void Test_lazy_registration_is_a_singleton_created_once_with_concurrent_resolutions()
    {
        SlowService.Reset();
        var container = new TypeContainer();
        container.RegisterType<SlowService>(lazy: true);

        var instances = ResolveConcurrently(() => container.Resolve<SlowService>());

        Assert.AreEqual(1, SlowService.Created, "Created");
        Assert.AreEqual(1, instances.Distinct().Count(), "distinct instances");
    }

    [Test]
    public void Test_lazy_provider_is_created_once_with_concurrent_resolutions()
    {
        var created = 0;
        var container = new TypeContainer();
        container.RegisterProvider<ISimpleClassWithInterface>((_, _) =>
        {
            Interlocked.Increment(ref created);
            Thread.Sleep(20);
            return new SimpleClassWithInterface();
        }, lazy: true);

        var instances = ResolveConcurrently(() => container.Resolve<ISimpleClassWithInterface>());

        Assert.AreEqual(1, created, "created");
        Assert.AreEqual(1, instances.Distinct().Count(), "distinct instances");
    }

    [Test]
    public void Test_transient_creates_one_instance_per_resolution()
    {
        var container = new TypeContainer();
        container.RegisterType<SimpleClass>(Lifetime.Transient);

        var instance1 = container.Resolve<SimpleClass>();
        var instance2 = container.Resolve<SimpleClass>();

        Assert.AreNotSame(instance1, instance2);
    }

    [Test]
    public void Test_singleton_generic_type_is_shared_per_closed_type()
    {
        var container = new TypeContainer();
        container.RegisterType(typeof(GenericClass<>), (Type?)null, Lifetime.Singleton);

        var string1 = container.Resolve<GenericClass<string>>();
        var string2 = container.Resolve<GenericClass<string>>();
        var int1 = container.Resolve<GenericClass<int>>();

        Assert.AreSame(string1, string2);
        Assert.AreNotSame((object)string1, (object)int1);
    }

    [Test]
    public void Test_singleton_registered_with_several_types_shares_the_instance()
    {
        var container = new TypeContainer();
        container.RegisterType(typeof(SimpleClassWithInterface), new[] { typeof(SimpleClassWithInterface), typeof(ISimpleClassWithInterface) }, Lifetime.Singleton);

        Assert.AreSame(container.Resolve<SimpleClassWithInterface>(), container.Resolve<ISimpleClassWithInterface>());
    }

    [Test]
    public void Test_failed_singleton_creation_is_not_cached()
    {
        var attempts = 0;
        var container = new TypeContainer();
        container.RegisterProvider(typeof(ISimpleClassWithInterface), (_, _) => ++attempts == 1 ? throw new InvalidOperationException("boom") : new SimpleClassWithInterface(), Lifetime.Singleton);

        Assert.Throws<InvalidOperationException>(() => container.Resolve<ISimpleClassWithInterface>());
        var instance = container.Resolve<ISimpleClassWithInterface>();

        Assert.NotNull(instance);
        Assert.AreSame(instance, container.Resolve<ISimpleClassWithInterface>());
    }

    private static List<T> ResolveConcurrently<T>(Func<T?> resolve) where T : class
    {
        using var barrier = new Barrier(ConcurrentResolutions);
        var tasks = Enumerable.Range(0, ConcurrentResolutions)
            .Select(_ => Task.Factory.StartNew(() =>
            {
                barrier.SignalAndWait();
                return resolve()!;
            }, TaskCreationOptions.LongRunning))
            .ToArray();

        Task.WaitAll(tasks);
        return tasks.Select(x => x.Result).ToList();
    }

    private class SlowService
    {
        private static int _created;

        public SlowService()
        {
            Interlocked.Increment(ref _created);
            Thread.Sleep(20);
        }

        public static int Created => _created;

        public static void Reset() => _created = 0;
    }
}
