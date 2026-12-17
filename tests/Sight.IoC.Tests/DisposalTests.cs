using System.Threading;
using Sight.IoC.Tests.Models;

namespace Sight.IoC.Tests;

public class DisposalTests
{
    [Test]
    public void Test_singletons_are_disposed_in_reverse_order_of_creation()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterProvider(typeof(Resource1), (_, _) => new Resource1(log), Lifetime.Singleton);
        container.RegisterProvider(typeof(Resource2), (_, _) => new Resource2(log), Lifetime.Singleton);
        container.RegisterProvider(typeof(Resource3), (_, _) => new Resource3(log), Lifetime.Singleton);

        container.Resolve<Resource2>();
        container.Resolve<Resource3>();
        container.Resolve<Resource1>();
        container.Dispose();

        CollectionAssert.AreEqual(new[] { "Resource1", "Resource3", "Resource2" }, log);
    }

    [Test]
    public void Test_singleton_dependency_is_disposed_after_its_dependent()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterInstance(log);
        container.RegisterType<Dependent>(Lifetime.Singleton);
        container.RegisterType<Dependency>(Lifetime.Singleton);

        container.Resolve<Dependent>();
        container.Dispose();

        CollectionAssert.AreEqual(new[] { "Dependent", "Dependency" }, log);
    }

    [Test]
    public async Task Test_async_disposal_prefers_async_disposable()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterProvider(typeof(BothDisposable), (_, _) => new BothDisposable(log), Lifetime.Singleton);
        container.Resolve<BothDisposable>();

        await container.DisposeAsync();

        CollectionAssert.AreEqual(new[] { "DisposeAsync" }, log);
    }

    [Test]
    public void Test_sync_disposal_prefers_disposable_and_supports_async_only_services()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterProvider(typeof(BothDisposable), (_, _) => new BothDisposable(log), Lifetime.Singleton);
        container.RegisterProvider(typeof(AsyncOnlyDisposable), (_, _) => new AsyncOnlyDisposable(log), Lifetime.Singleton);
        container.Resolve<BothDisposable>();
        container.Resolve<AsyncOnlyDisposable>();

        container.Dispose();

        CollectionAssert.AreEqual(new[] { "AsyncOnly", "Dispose" }, log);
    }

    [Test]
    public void Test_transients_are_not_tracked()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterProvider(typeof(Resource1), (_, _) => new Resource1(log), Lifetime.Transient);

        container.Resolve<Resource1>();
        container.Resolve<Resource1>();
        container.Dispose();

        CollectionAssert.IsEmpty(log);
    }

    [Test]
    public void Test_owned_instance_is_disposed_and_not_owned_instance_is_not()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterInstance(new Resource1(log), owned: true);
        container.RegisterInstance(new Resource2(log), owned: false);
        container.RegisterInstance(new Resource3(log));

        container.Dispose();

        CollectionAssert.AreEqual(new[] { "Resource1" }, log);
    }

    [Test]
    public void Test_owned_instances_and_singletons_share_the_reverse_creation_order()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterInstance(new Resource1(log), owned: true);
        container.RegisterProvider(typeof(Resource2), (_, _) => new Resource2(log), Lifetime.Singleton);
        container.Resolve<Resource2>();
        container.RegisterInstance(new Resource3(log), owned: true);

        container.Dispose();

        CollectionAssert.AreEqual(new[] { "Resource3", "Resource2", "Resource1" }, log);
    }

    [Test]
    public void Test_instance_registered_under_several_registrations_is_disposed_once()
    {
        var log = new List<string>();
        var resource = new Resource1(log);
        var container = new TypeContainer();
        container.RegisterInstance(resource, owned: true);
        container.RegisterInstance(resource, owned: true, name: "other");

        container.Dispose();

        CollectionAssert.AreEqual(new[] { "Resource1" }, log);
    }

    [Test]
    public void Test_resolution_after_disposal_throws()
    {
        var container = new TypeContainer();
        container.RegisterType<SimpleClass>(Lifetime.Singleton);
        container.Resolve<SimpleClass>();
        container.Dispose();

        var ex = Assert.Throws<ObjectDisposedException>(() => container.Resolve<SimpleClass>());
        StringAssert.Contains("disposed", ex!.Message);
        Assert.Throws<ObjectDisposedException>(() => container.Register(new Registration(typeof(string), (_, _) => "")));
        Assert.Throws<ObjectDisposedException>(() => container.AsReadOnly().Resolve<SimpleClass>());
    }

    [Test]
    public void Test_dispose_is_idempotent()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterInstance(new Resource1(log), owned: true);

        container.Dispose();
        container.Dispose();

        Assert.AreEqual(1, log.Count);
        Assert.True(container.IsDisposed);
    }

    [Test]
    public async Task Test_async_dispose_after_dispose_does_nothing()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterInstance(new Resource1(log), owned: true);

        container.Dispose();
        await container.DisposeAsync();

        Assert.AreEqual(1, log.Count);
    }

    [Test]
    public void Test_all_services_are_disposed_even_if_one_throws()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterInstance(new Resource1(log), owned: true);
        container.RegisterInstance(new ThrowingDisposable(), owned: true);
        container.RegisterInstance(new Resource3(log), owned: true);

        var ex = Assert.Throws<InvalidOperationException>(() => container.Dispose());

        Assert.AreEqual("dispose failure", ex!.Message);
        CollectionAssert.AreEqual(new[] { "Resource3", "Resource1" }, log);
    }

    [Test]
    public void Test_several_failures_are_aggregated()
    {
        var container = new TypeContainer();
        container.RegisterInstance(new ThrowingDisposable(), owned: true);
        container.RegisterProvider(typeof(OtherThrowingDisposable), (_, _) => new OtherThrowingDisposable(), Lifetime.Singleton);
        container.Resolve<OtherThrowingDisposable>();

        var ex = Assert.Throws<AggregateException>(() => container.Dispose());

        Assert.AreEqual(2, ex!.InnerExceptions.Count);
    }

    [Test]
    public void Test_owned_registration_requires_a_registrar_that_tracks_instances()
    {
        ITypeRegistrar registrar = new RegistrarWithoutTracking();

        var ex = Assert.Throws<IoCException>(() => registrar.RegisterInstance(new SimpleClass(), owned: true));

        StringAssert.Contains(nameof(IDisposalTracker), ex!.Message);
    }

    [Test]
    public async Task Test_async_singleton_is_disposed_with_the_container()
    {
        var log = new List<string>();
        var container = new TypeContainer();
        container.RegisterProvider<Task<Resource1>>(async (_, _) =>
        {
            await Task.Delay(5);
            return new Resource1(log);
        }, Lifetime.Singleton);

        await container.ResolveAsync<Resource1>();
        await Task.Delay(50);
        await container.DisposeAsync();

        CollectionAssert.AreEqual(new[] { "Resource1" }, log);
    }

    [Test]
    public void Test_concurrent_resolution_and_disposal_never_leaks_a_singleton()
    {
        for (var i = 0; i < 50; i++)
        {
            var log = new List<string>();
            var created = 0;
            var container = new TypeContainer();
            container.RegisterProvider(typeof(Resource1), (_, _) =>
            {
                Interlocked.Increment(ref created);
                lock (log) log.Add("created");
                return new Resource1(log);
            }, Lifetime.Singleton);

            var resolve = Task.Run(() =>
            {
                try { container.Resolve<Resource1>(); }
                catch (ObjectDisposedException) { }
            });
            container.Dispose();
            resolve.Wait();

            lock (log)
            {
                Assert.AreEqual(created, log.Count(x => x == "Resource1"), "every created singleton is disposed");
            }
        }
    }

    private class Resource1 : IDisposable
    {
        private readonly List<string> _log;
        public Resource1(List<string> log) => _log = log;
        public void Dispose() { lock (_log) _log.Add("Resource1"); }
    }

    private class Resource2 : IDisposable
    {
        private readonly List<string> _log;
        public Resource2(List<string> log) => _log = log;
        public void Dispose() { lock (_log) _log.Add("Resource2"); }
    }

    private class Resource3 : IDisposable
    {
        private readonly List<string> _log;
        public Resource3(List<string> log) => _log = log;
        public void Dispose() { lock (_log) _log.Add("Resource3"); }
    }

    private class Dependency : IDisposable
    {
        private readonly List<string> _log;
        public Dependency(List<string> log) => _log = log;
        public void Dispose() => _log.Add("Dependency");
    }

    private class Dependent : IDisposable
    {
        private readonly List<string> _log;
        public Dependent(Dependency dependency, List<string> log) => _log = log;
        public void Dispose() => _log.Add("Dependent");
    }

    private class BothDisposable : IDisposable, IAsyncDisposable
    {
        private readonly List<string> _log;
        public BothDisposable(List<string> log) => _log = log;
        public void Dispose() => _log.Add("Dispose");
        public ValueTask DisposeAsync()
        {
            _log.Add("DisposeAsync");
            return default;
        }
    }

    private class AsyncOnlyDisposable : IAsyncDisposable
    {
        private readonly List<string> _log;
        public AsyncOnlyDisposable(List<string> log) => _log = log;
        public async ValueTask DisposeAsync()
        {
            await Task.Delay(5);
            _log.Add("AsyncOnly");
        }
    }

    private class ThrowingDisposable : IDisposable
    {
        public void Dispose() => throw new InvalidOperationException("dispose failure");
    }

    private class OtherThrowingDisposable : IDisposable
    {
        public void Dispose() => throw new NotSupportedException("other failure");
    }

    private class RegistrarWithoutTracking : ITypeRegistrar
    {
        public void Register(Registration registration)
        {
        }
    }
}
