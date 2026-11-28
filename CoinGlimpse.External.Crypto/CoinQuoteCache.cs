using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Headers;
using System.Threading.Tasks;

namespace CoinGlimpse.External.Crypto
{
    public sealed class CoinQuoteCache(TimeProvider clock)
    {
        private readonly object _gate = new();
        private readonly OnDemandCache<Key, CoinQuoteBatch> _batches = new(clock, batch => batch.RetrievedAt);

        private readonly Dictionary<Provider, DateTimeOffset> _cooldowns = new();

        internal Task<CoinQuoteBatch> GetOrFetch(Key key, TimeSpan duration, int capacity,
            Func<Task<CoinQuoteBatch>> fetch, out bool hit) =>
            _batches.GetOrFetch(key, duration, capacity, fetch, out hit);

        internal void CheckCooldown(Provider provider)
        {
            lock (_gate)
            {
                if (!_cooldowns.TryGetValue(provider, out var until))
                    return;
                var remaining = until - clock.GetUtcNow();
                if (remaining > TimeSpan.Zero)
                    throw new CoinGeckoApiException(429, "CoinGecko is rate limiting requests.",
                        new RetryConditionHeaderValue(TimeSpan.FromSeconds(Math.Ceiling(remaining.TotalSeconds))));
                _cooldowns.Remove(provider);
            }
        }

        internal void RecordCooldown(Provider provider, TimeSpan delay)
        {
            lock (_gate)
            {
                var now = clock.GetUtcNow();
                foreach (var expired in _cooldowns.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
                    _cooldowns.Remove(expired);
                if (delay <= TimeSpan.Zero)
                    return;
                var until = delay >= DateTimeOffset.MaxValue - now ? DateTimeOffset.MaxValue : now + delay;
                if (until > _cooldowns.GetValueOrDefault(provider))
                    _cooldowns[provider] = until;
            }
        }

        internal TimeProvider Clock => clock;
        internal readonly record struct Provider(Uri BaseAddress, CoinGeckoPlan Plan, string CredentialHash);
        internal readonly record struct Key(Provider Provider, string Currency, string Ids);

    }
}
