namespace Sight.IoC;

/// <summary>
/// Describe an object that owns service instances and disposes them when it is disposed.
/// Registration methods use it, when the registrar implements it, to track singletons they create and owned instances
/// </summary>
public interface IDisposalTracker
{
    /// <summary>
    /// Indicates if the owner is disposed
    /// </summary>
    public bool IsDisposed { get; }

    /// <summary>
    /// Take ownership of an instance. It is disposed with the owner, in the reverse order of tracking.
    /// Instances that are neither <see cref="IDisposable"/> nor <see cref="IAsyncDisposable"/> are ignored.
    /// If the owner is already disposed, the instance is disposed immediately and an <see cref="ObjectDisposedException"/> is thrown
    /// </summary>
    /// <exception cref="ObjectDisposedException"/>
    public void Track(object instance);
}
