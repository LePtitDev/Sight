using System.Threading.Tasks;
using Sight.IoC.Internal;

namespace Sight.IoC;

/// <summary>
/// Implementation of <see cref="ITypeContainer"/>.
/// The container owns the singletons it creates and the instances registered as owned: they are disposed with the container,
/// in the reverse order of their creation (<see cref="IAsyncDisposable"/> is preferred to <see cref="IDisposable"/>).
/// Transient instances are not tracked
/// </summary>
public class TypeContainer : TypeResolver, ITypeContainer, IDisposalTracker, IDisposable, IAsyncDisposable
{
    private readonly ICollection<Registration> _registrations;
    private readonly object _disposeLock = new object();
    private List<object>? _owned = new List<object>();
    private HashSet<object>? _ownedSet = new HashSet<object>(DisposalHelpers.ReferenceComparer.Instance);
    private volatile bool _disposed;

    /// <summary>
    /// Initialize a new instance of <see cref="TypeContainer"/> class
    /// </summary>
    public TypeContainer()
        : this(new List<Registration>())
    {
    }

    /// <summary>
    /// Initialize a new instance of <see cref="TypeContainer"/> class
    /// </summary>
    public TypeContainer(ICollection<Registration> registrations)
        : this(new CreateOptions(registrations, new object()))
    {
    }

    /// <summary>
    /// Initialize a new instance of <see cref="TypeContainer"/> class
    /// </summary>
    public TypeContainer(CreateOptions createOptions)
        : base(new TypeResolver.CreateOptions(createOptions.Registrations)
        {
            SyncRoot = createOptions.SyncRoot,
            Predicate = createOptions.Predicate,
            Fallback = createOptions.Fallback
        })
    {
        _registrations = createOptions.Registrations;
    }

    /// <inheritdoc />
    public void Register(Registration registration)
    {
        ThrowIfDisposed();
        EnsureSync(() => _registrations.Add(registration));
    }

    /// <inheritdoc />
    public bool IsDisposed
    {
        get
        {
            lock (_disposeLock)
            {
                return _disposed;
            }
        }
    }

    /// <inheritdoc />
    public void Track(object instance)
    {
        if (instance == null)
            throw new ArgumentNullException(nameof(instance));

        if (!DisposalHelpers.IsDisposable(instance))
            return;

        lock (_disposeLock)
        {
            if (!_disposed)
            {
                if (_ownedSet!.Add(instance))
                    _owned!.Add(instance);

                return;
            }
        }

        // Already disposed: nobody will dispose it later
        DisposeInstance(instance);
        throw DisposalHelpers.CreateDisposedException();
    }

    /// <summary>
    /// Dispose owned instances in the reverse order of their creation. Every instance is disposed even if one of them throws
    /// </summary>
    /// <exception cref="AggregateException">Several instances threw while being disposed</exception>
    public void Dispose()
    {
        var owned = TakeOwned();
        if (owned == null)
            return;

        List<Exception>? errors = null;
        for (var i = owned.Count - 1; i >= 0; i--)
        {
            try
            {
                DisposeInstance(owned[i]);
            }
            catch (Exception ex)
            {
                (errors ??= new List<Exception>()).Add(ex);
            }
        }

        ThrowErrors(errors);
    }

    /// <summary>
    /// Dispose owned instances in the reverse order of their creation, <see cref="IAsyncDisposable"/> is preferred to <see cref="IDisposable"/>.
    /// Every instance is disposed even if one of them throws
    /// </summary>
    /// <exception cref="AggregateException">Several instances threw while being disposed</exception>
    public async ValueTask DisposeAsync()
    {
        var owned = TakeOwned();
        if (owned == null)
            return;

        List<Exception>? errors = null;
        for (var i = owned.Count - 1; i >= 0; i--)
        {
            try
            {
                if (owned[i] is IAsyncDisposable asyncDisposable)
                    await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                else
                    ((IDisposable)owned[i]).Dispose();
            }
            catch (Exception ex)
            {
                (errors ??= new List<Exception>()).Add(ex);
            }
        }

        ThrowErrors(errors);
    }

    /// <inheritdoc />
    protected override void ThrowIfDisposed()
    {
        if (IsDisposed)
            throw DisposalHelpers.CreateDisposedException();
    }

    private List<object>? TakeOwned()
    {
        lock (_disposeLock)
        {
            if (_disposed)
                return null;

            _disposed = true;
            var owned = _owned;
            _owned = null;
            _ownedSet = null;
            return owned;
        }
    }

    private static void DisposeInstance(object instance)
    {
        if (instance is IDisposable disposable)
        {
            disposable.Dispose();
        }
        else if (instance is IAsyncDisposable asyncDisposable)
        {
            // Run on the thread pool so a synchronization context cannot deadlock the wait
            Task.Run(() => asyncDisposable.DisposeAsync().AsTask()).GetAwaiter().GetResult();
        }
    }

    private static void ThrowErrors(List<Exception>? errors)
    {
        if (errors == null)
            return;

        if (errors.Count == 1)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();

        throw new AggregateException("Some services failed to dispose", errors);
    }

    /// <summary>
    /// Describes initialization options of <see cref="TypeContainer"/>
    /// </summary>
    public new class CreateOptions
    {
        /// <summary>
        /// Initialize a new instance of <see cref="CreateOptions"/> class
        /// </summary>
        public CreateOptions()
            : this(new List<Registration>(), new object())
        {
        }

        /// <summary>
        /// Initialize a new instance of <see cref="CreateOptions"/> class
        /// </summary>
        public CreateOptions(ICollection<Registration> registrations, object? syncRoot = null)
        {
            Registrations = registrations;
            SyncRoot = syncRoot;
        }

        /// <summary>
        /// Registrations collection
        /// </summary>
        public ICollection<Registration> Registrations { get; }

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
