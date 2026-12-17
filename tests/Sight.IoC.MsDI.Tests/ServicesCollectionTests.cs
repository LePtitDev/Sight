using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Sight.IoC.MsDI.Tests;

public class ServicesCollectionTests
{
    [Test]
    public void Test_singleton_is_the_same_instance_for_every_resolution()
    {
        var provider = Import(s => s.AddSingleton<IService, Service>());

        Assert.AreSame(provider.GetService<IService>(), provider.GetService<IService>());
    }

    [Test]
    public void Test_transient_is_a_new_instance_for_every_resolution()
    {
        var provider = Import(s => s.AddTransient<IService, Service>());

        Assert.AreNotSame(provider.GetService<IService>(), provider.GetService<IService>());
    }

    [Test]
    public void Test_scoped_is_an_instance_of_the_root_scope()
    {
        var provider = Import(s => s.AddScoped<IService, Service>());

        var root = provider.GetService<IService>();
        using var scope = provider.GetRequiredService<IServiceScopeFactory>().CreateScope();

        Assert.AreSame(root, provider.GetService<IService>());
        Assert.AreSame(root, scope.ServiceProvider.GetService<IService>());
    }

    [Test]
    public void Test_factory_lifetimes_are_respected()
    {
        var created = 0;
        var provider = Import(s =>
        {
            s.AddSingleton<ISingleton>(_ => new Singleton(++created));
            s.AddTransient<ITransient>(_ => new Transient(++created));
        });

        Assert.AreSame(provider.GetService<ISingleton>(), provider.GetService<ISingleton>());
        Assert.AreNotSame(provider.GetService<ITransient>(), provider.GetService<ITransient>());
        Assert.AreEqual(3, created);
    }

    [Test]
    public void Test_factory_receives_a_provider_that_resolves_dependencies()
    {
        var provider = Import(s =>
        {
            s.AddSingleton<IService, Service>();
            s.AddSingleton(sp => new Consumer(sp.GetRequiredService<IService>()));
        });

        Assert.AreSame(provider.GetService<IService>(), provider.GetRequiredService<Consumer>().Service);
    }

    [Test]
    public void Test_instance_is_registered_and_not_disposed_by_the_container()
    {
        var instance = new DisposableService();
        var container = new TypeContainer();
        container.RegisterServicesCollection(new ServiceCollection().AddSingleton<IService>(instance));

        Assert.AreSame(instance, container.GetServiceProvider().GetService<IService>());
        container.Dispose();

        Assert.False(instance.Disposed);
    }

    [Test]
    public void Test_singletons_created_from_collection_are_disposed_with_the_container()
    {
        var container = new TypeContainer();
        container.RegisterServicesCollection(new ServiceCollection().AddSingleton<IService, DisposableService>());
        var service = (DisposableService)container.GetServiceProvider().GetRequiredService<IService>();

        container.Dispose();

        Assert.True(service.Disposed);
    }

    [Test]
    public void Test_open_generics_are_kept()
    {
        var provider = Import(s =>
        {
            s.AddSingleton<IService, Service>();
            s.AddSingleton(typeof(IRepository<>), typeof(Repository<>));
        });

        var repository = provider.GetRequiredService<IRepository<string>>();

        Assert.IsInstanceOf<Repository<string>>(repository);
        Assert.AreSame(repository, provider.GetRequiredService<IRepository<string>>());
        Assert.AreNotSame((object)repository, provider.GetRequiredService<IRepository<int>>());
    }

    [Test]
    public void Test_multiple_registrations_are_resolved_as_enumerable_and_last_one_wins()
    {
        var provider = Import(s =>
        {
            s.AddSingleton<IService, Service>();
            s.AddSingleton<IService, OtherService>();
        });

        Assert.IsInstanceOf<OtherService>(provider.GetRequiredService<IService>());
        Assert.AreEqual(2, provider.GetServices<IService>().Count());
    }

    [Test]
    public void Test_keyed_service_is_refused_with_its_name_and_nothing_is_registered()
    {
        var container = new TypeContainer();
        var services = new ServiceCollection();
        services.AddSingleton<IOtherService, OtherService>();
        services.AddKeyedSingleton<IService, Service>("main");

        var ex = Assert.Throws<IoCException>(() => container.RegisterServicesCollection(services));

        StringAssert.Contains(typeof(IService).FullName!, ex!.Message);
        StringAssert.Contains("main", ex.Message);
        Assert.False(container.IsRegistered<IOtherService>());
    }

    [Test]
    public void Test_scope_factory_creates_scopes_that_do_not_dispose_singletons()
    {
        var container = new TypeContainer();
        container.RegisterServicesCollection(new ServiceCollection().AddSingleton<IService, DisposableService>().AddScoped<IOtherService, OtherService>());
        var provider = container.GetServiceProvider();
        var singleton = (DisposableService)provider.GetRequiredService<IService>();

        using (var scope = provider.GetRequiredService<IServiceScopeFactory>().CreateScope())
        {
            Assert.AreSame(singleton, scope.ServiceProvider.GetRequiredService<IService>());
            Assert.NotNull(scope.ServiceProvider.GetService<IOtherService>());
        }

        Assert.False(singleton.Disposed);
        Assert.AreSame(provider.GetService<IServiceScopeFactory>(), provider.GetService<IServiceScopeFactory>());
        Assert.NotNull(container.Resolve<IServiceScopeFactory>());
    }

    [Test]
    public void Test_async_scope_can_be_created_and_disposed()
    {
        var provider = Import(s => s.AddScoped<IService, Service>());

        Assert.DoesNotThrowAsync(async () =>
        {
            await using var scope = provider.CreateAsyncScope();
            Assert.NotNull(scope.ServiceProvider.GetService<IService>());
        });
    }

    [Test]
    public void Test_service_provider_is_service_answers_for_registered_services_only()
    {
        var provider = Import(s =>
        {
            s.AddSingleton<IService, Service>();
            s.AddSingleton(typeof(IRepository<>), typeof(Repository<>));
        });
        var isService = provider.GetRequiredService<IServiceProviderIsService>();

        Assert.True(isService.IsService(typeof(IService)));
        Assert.True(isService.IsService(typeof(IRepository<string>)));
        Assert.True(isService.IsService(typeof(IEnumerable<IService>)));
        Assert.False(isService.IsService(typeof(IOtherService)));
        Assert.False(isService.IsService(typeof(IRepository<>)));
    }

    [Test]
    public void Test_provider_provides_itself_and_required_service_throws_when_missing()
    {
        var provider = Import(_ => { });

        Assert.AreSame(provider, provider.GetRequiredService<IServiceProvider>());
        Assert.Throws<IoCException>(() => provider.GetRequiredService<IService>());
    }

    [Test]
    public void Test_provider_wrapping_a_container_without_import_provides_built_in_services()
    {
        var container = new TypeContainer();
        container.RegisterType<Service, IService>(Lifetime.Singleton);
        var provider = container.GetServiceProvider();

        Assert.NotNull(provider.GetService<IServiceScopeFactory>());
        Assert.NotNull(provider.GetService<IServiceProviderIsService>());
        Assert.True(provider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(IService)));
    }

    [Test]
    public void Test_logging_factory_is_unique_and_loggers_work()
    {
        var provider = Import(s => s.AddLogging());

        var factory1 = provider.GetRequiredService<ILoggerFactory>();
        var factory2 = provider.GetRequiredService<ILoggerFactory>();
        var logger = provider.GetRequiredService<ILogger<ServicesCollectionTests>>();

        Assert.AreSame(factory1, factory2);
        Assert.NotNull(logger);
        Assert.DoesNotThrow(() => logger.LogInformation("hello"));
    }

    [Test]
    public void Test_logging_providers_are_used_by_the_factory()
    {
        var sink = new SinkProvider();
        var provider = Import(s => s.AddLogging(b => b.AddProvider(sink).SetMinimumLevel(LogLevel.Debug)));

        provider.GetRequiredService<ILogger<ServicesCollectionTests>>().LogWarning("message");

        CollectionAssert.AreEqual(new[] { "message" }, sink.Messages);
    }

    [Test]
    public void Test_options_monitor_follows_changes()
    {
        var source = new ChangeSource();
        var value = "first";
        var provider = Import(s =>
        {
            s.AddOptions();
            s.Configure<SampleOptions>(o => o.Value = value);
            s.AddSingleton<IOptionsChangeTokenSource<SampleOptions>>(source);
        });
        var monitor = provider.GetRequiredService<IOptionsMonitor<SampleOptions>>();
        var notified = 0;
        using var _ = monitor.OnChange(_ => notified++);

        Assert.AreEqual("first", monitor.CurrentValue.Value);
        Assert.AreEqual("first", provider.GetRequiredService<IOptions<SampleOptions>>().Value.Value);

        value = "second";
        source.Change();

        Assert.AreEqual("second", monitor.CurrentValue.Value);
        Assert.AreEqual(1, notified);
        Assert.AreSame(monitor, provider.GetRequiredService<IOptionsMonitor<SampleOptions>>());
    }

    [Test]
    public void Test_http_client_factory_creates_clients()
    {
        var provider = Import(s =>
        {
            s.AddLogging();
            s.AddHttpClient();
            s.AddHttpClient("named", c => c.BaseAddress = new Uri("http://localhost/named/"));
        });

        var factory = provider.GetRequiredService<IHttpClientFactory>();
        using var client = factory.CreateClient();
        using var named = factory.CreateClient("named");

        Assert.NotNull(client);
        Assert.AreEqual("http://localhost/named/", named.BaseAddress!.ToString());
        Assert.AreSame(factory, provider.GetRequiredService<IHttpClientFactory>());
    }

    [Test]
    public void Test_typed_http_client_is_supported()
    {
        var provider = Import(s =>
        {
            s.AddLogging();
            s.AddHttpClient<TypedClient>();
        });

        using var scope = provider.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<TypedClient>();

        Assert.NotNull(client.Http);
    }

    [Test]
    public void Test_container_dispose_disposes_services_created_from_collection()
    {
        var container = new TypeContainer();
        container.RegisterServicesCollection(new ServiceCollection().AddLogging().AddHttpClient());
        var provider = container.GetServiceProvider();
        provider.GetRequiredService<IHttpClientFactory>().CreateClient();

        Assert.DoesNotThrow(() => container.Dispose());
        Assert.Throws<ObjectDisposedException>(() => provider.GetService<ILoggerFactory>());
    }

    private static IServiceProvider Import(Action<IServiceCollection> configure)
    {
        var services = new ServiceCollection();
        configure(services);

        var container = new TypeContainer();
        container.RegisterServicesCollection(services);
        return container.GetServiceProvider();
    }

    public interface IService
    {
    }

    public interface IOtherService
    {
    }

    public interface ISingleton
    {
    }

    public interface ITransient
    {
    }

    public interface IRepository<T>
    {
    }

    public class Service : IService
    {
    }

    public class OtherService : IService, IOtherService
    {
    }

    public class DisposableService : IService, IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }

    public class Singleton : ISingleton
    {
        public Singleton(int id)
        {
        }
    }

    public class Transient : ITransient
    {
        public Transient(int id)
        {
        }
    }

    public class Repository<T> : IRepository<T>
    {
        public Repository(IService service)
        {
        }
    }

    public class Consumer
    {
        public Consumer(IService service)
        {
            Service = service;
        }

        public IService Service { get; }
    }

    public class TypedClient
    {
        public TypedClient(HttpClient http)
        {
            Http = http;
        }

        public HttpClient Http { get; }
    }

    public class SampleOptions
    {
        public string? Value { get; set; }
    }

    private class ChangeSource : IOptionsChangeTokenSource<SampleOptions>
    {
        private CancellationTokenSource _source = new CancellationTokenSource();

        public string? Name => Options.DefaultName;

        public IChangeToken GetChangeToken() => new CancellationChangeToken(_source.Token);

        public void Change()
        {
            var previous = _source;
            _source = new CancellationTokenSource();
            previous.Cancel();
        }
    }

    private class SinkProvider : ILoggerProvider
    {
        public List<string> Messages { get; } = new List<string>();

        public ILogger CreateLogger(string categoryName) => new Sink(Messages);

        public void Dispose()
        {
        }

        private class Sink : ILogger
        {
            private readonly List<string> _messages;

            public Sink(List<string> messages) => _messages = messages;

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => _messages.Add(formatter(state, exception));
        }
    }
}
