using System.Threading.Tasks;

namespace Sight.IoC.Internal;

internal static class DisposalHelpers
{
    public static bool IsDisposable(object instance)
    {
        return instance is IDisposable || instance is IAsyncDisposable;
    }

    public static void ThrowIfDisposed(IDisposalTracker? tracker)
    {
        if (tracker is { IsDisposed: true })
            throw CreateDisposedException();
    }

    public static ObjectDisposedException CreateDisposedException()
    {
        return new ObjectDisposedException(nameof(TypeContainer), "The container is disposed, it cannot resolve services anymore");
    }

    /// <summary>
    /// Track an instance that has just been created by the container. For an asynchronous creation the result of the task is tracked when it completes
    /// </summary>
    public static void TrackCreated(IDisposalTracker? tracker, object value)
    {
        if (tracker == null)
            return;

        if (value is Task task)
        {
            if (AsyncHelpers.IsTaskType(task.GetType()))
            {
                task.ContinueWith(t =>
                {
                    var result = AsyncHelpers.GetTaskResult(t);
                    if (result != null && IsDisposable(result))
                    {
                        try
                        {
                            tracker.Track(result);
                        }
                        catch (ObjectDisposedException)
                        {
                            // The container was disposed during the creation, the instance is already disposed
                        }
                    }
                }, default, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            }

            return;
        }

        if (IsDisposable(value))
            tracker.Track(value);
    }

    public sealed class ReferenceComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceComparer Instance = new ReferenceComparer();

        public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

        public int GetHashCode(object obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }
}
