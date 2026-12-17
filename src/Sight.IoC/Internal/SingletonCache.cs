using System.Collections.Concurrent;

namespace Sight.IoC.Internal;

/// <summary>
/// Keep singleton instances and guarantee that an instance is created only once per key, even with concurrent resolutions
/// </summary>
internal sealed class SingletonCache
{
    private readonly ConcurrentDictionary<Type, Slot> _slots = new ConcurrentDictionary<Type, Slot>();

    public bool Contains(Type key)
    {
        return _slots.TryGetValue(key, out var slot) && slot.Created;
    }

    public object GetOrCreate(Type key, Func<object> create)
    {
        var slot = _slots.GetOrAdd(key, _ => new Slot());
        if (slot.Created)
            return slot.Value!;

        lock (slot.Lock)
        {
            if (!slot.Created)
            {
                // A failed creation is not cached, so the next resolution can retry
                slot.Value = create();
                slot.Created = true;
            }

            return slot.Value!;
        }
    }

    private sealed class Slot
    {
        public readonly object Lock = new object();

        public volatile bool Created;

        public object? Value;
    }
}
