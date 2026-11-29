using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CoinGlimpse.External.Crypto
{
    internal sealed class OnDemandCache<TKey, TValue>(TimeProvider clock, Func<TValue, DateTimeOffset> retrievedAt)
    {
        private readonly object _gate = new();
        private readonly Dictionary<TKey, Entry> _entries = new();
        private readonly Dictionary<TKey, Lazy<Task<TValue>>> _pending = new();

        internal Task<TValue> GetOrFetch(TKey key, TimeSpan duration, int capacity,
            Func<Task<TValue>> fetch, out bool hit)
        {
            Lazy<Task<TValue>> pending;
            lock (_gate)
            {
                if (duration > TimeSpan.Zero && capacity > 0 && _entries.TryGetValue(key, out var entry)
                    && clock.GetUtcNow() < entry.ExpiresAt)
                {
                    hit = true;
                    return Task.FromResult(entry.Value);
                }
                hit = false;
                if (!_pending.TryGetValue(key, out pending))
                {
                    pending = new(() => FetchAndStoreAsync(key, duration, capacity, fetch));
                    _pending.Add(key, pending);
                }
            }
            return pending.Value;
        }

        private async Task<TValue> FetchAndStoreAsync(TKey key, TimeSpan duration, int capacity,
            Func<Task<TValue>> fetch)
        {
            try
            {
                var value = await fetch().ConfigureAwait(false);
                if (duration > TimeSpan.Zero && capacity > 0)
                {
                    lock (_gate)
                    {
                        while (!_entries.ContainsKey(key) && _entries.Count >= capacity)
                            _entries.Remove(_entries.MinBy(pair => pair.Value.ExpiresAt).Key);
                        _entries[key] = new Entry(value, retrievedAt(value) + duration);
                    }
                }
                return value;
            }
            finally
            {
                lock (_gate)
                    _pending.Remove(key);
            }
        }

        private sealed record Entry(TValue Value, DateTimeOffset ExpiresAt);
    }
}
