using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CoinGlimpse.External.Crypto
{
    public sealed record ExchangeListItem(string Id, string Name);
    public sealed record ExchangeList(DateTimeOffset RetrievedAt, IReadOnlyList<ExchangeListItem> Exchanges);

    public sealed class ExchangeDiscoveryCache(TimeProvider clock)
    {
        internal readonly record struct TickerKey(CoinQuoteCache.Provider Provider, string Coin, string Exchange, int Page);
        internal sealed record CachedPage(ExchangeTickerPage Page, DateTimeOffset RetrievedAt);
        internal OnDemandCache<TickerKey, CachedPage> Pages { get; } = new(clock, value => value.RetrievedAt);
        internal OnDemandCache<CoinQuoteCache.Provider, ExchangeList> Lists { get; } =
            new(clock, list => list.RetrievedAt);
    }

    public partial class CryptoManager
    {
        private static readonly TimeSpan ExchangeRequestBudget = TimeSpan.FromSeconds(30);
        private readonly ExchangeDiscoveryCache _exchanges;

        public Task<ExchangeList> GetExchangesAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var apiKey = _options.ApiKey;
            var provider = new CoinQuoteCache.Provider(_httpClient.BaseAddress, _options.Plan, ConvertCredentialToHash(apiKey));
            var pending = _exchanges.Lists.GetOrFetch(provider, _options.ExchangeListCacheDuration,
                _options.ExchangeListCacheCapacity, () => FetchExchangesAsync(provider, apiKey), out _);
            return pending.WaitAsync(cancellationToken);
        }

        private async Task<ExchangeList> FetchExchangesAsync(CoinQuoteCache.Provider provider, string apiKey)
        {
            const string endpoint = "exchanges/list";
            var startedAt = Stopwatch.GetTimestamp();
            using var timeout = new CancellationTokenSource(ExchangeRequestBudget, _clock);
            using var response = await SendWithRetryAsync(endpoint, endpoint, timeout.Token, (provider.Plan, apiKey),
                (startedAt, ExchangeRequestBudget), provider)
                .ConfigureAwait(false);
            var rows = await ReadJsonAsync<ExchangeListItem[]>(response, endpoint, timeout.Token).ConfigureAwait(false);
            if (rows.Any(row => string.IsNullOrWhiteSpace(row?.Id) || string.IsNullOrWhiteSpace(row.Name)))
                throw new JsonException("Exchange entries require an ID and display name.");
            return new ExchangeList(_clock.GetUtcNow(), Array.AsReadOnly(rows));
        }
    }
}
