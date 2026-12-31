namespace Chirp.Api.Caching;

/// <summary>
/// STEP 12 (Part 11): an LRU cache built by hand.
/// Dictionary = find any key in O(1). Linked list = order of use, most recent at the FRONT.
/// Read: move the node to the front. Full: remove the node at the BACK (least recently used).
/// </summary>
public sealed class LruCache<TKey, TValue>(int capacity, TimeSpan ttl) where TKey : notnull
{
    sealed record Entry(TKey Key, TValue Value, long ExpiresAt);

    readonly Dictionary<TKey, LinkedListNode<Entry>> _map = new();
    readonly LinkedList<Entry> _list = new();
    readonly object _gate = new();
    long _hits, _misses, _evictions;

    public bool TryGet(TKey key, out TValue value)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var node) && node.Value.ExpiresAt > Environment.TickCount64)
            {
                _list.Remove(node);          // used just now ->
                _list.AddFirst(node);        // move it to the front
                _hits++;
                value = node.Value.Value;
                return true;
            }
            _misses++;
            value = default!;
            return false;
        }
    }

    public void Set(TKey key, TValue value)
    {
        lock (_gate)
        {
            if (_map.Remove(key, out var old)) _list.Remove(old);
            if (_map.Count >= capacity)
            {
                var last = _list.Last!;      // least recently used
                _list.RemoveLast();
                _map.Remove(last.Value.Key);
                _evictions++;
            }
            _map[key] = _list.AddFirst(new Entry(key, value, Environment.TickCount64 + (long)ttl.TotalMilliseconds));
        }
    }

    public object Stats() { lock (_gate) return new { size = _map.Count, capacity, hits = _hits, misses = _misses, evictions = _evictions }; }
}
