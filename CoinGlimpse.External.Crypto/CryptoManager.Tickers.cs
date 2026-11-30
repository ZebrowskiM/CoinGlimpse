using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace CoinGlimpse.External.Crypto
{
    public sealed record ExchangeTicker(string ExchangeId, string ExchangeName, string BaseAsset,
        string QuoteAsset, decimal Last, DateTimeOffset Timestamp, bool IsStale);

    public sealed record ExchangeTickerPage(string CoinId, string ExchangeId, int Page,
        IReadOnlyList<ExchangeTicker> Tickers);

    public partial class CryptoManager
    {
        public async Task<ExchangeTickerPage> GetExchangeTickersAsync(string coinId, string exchangeId,
            int page = 1, CancellationToken cancellationToken = default)
        {
            var coin = NormalizeTickerId(coinId, nameof(coinId));
            var exchange = NormalizeTickerId(exchangeId, nameof(exchangeId));
            if (page < 1)
                throw new ArgumentOutOfRangeException(nameof(page), "Pages start at one.");

            cancellationToken.ThrowIfCancellationRequested();
            var apiKey = _options.ApiKey;
            var provider = new CoinQuoteCache.Provider(_httpClient.BaseAddress, _options.Plan, ConvertCredentialToHash(apiKey));
            var key = new ExchangeDiscoveryCache.TickerKey(provider, coin, exchange, page);
            var pending = _exchanges.Pages.GetOrFetch(key, _options.TickerCacheDuration, _options.TickerCacheCapacity,
                () => FetchTickerPageAsync(key, apiKey), out _);
            var cached = await pending.WaitAsync(cancellationToken).ConfigureAwait(false);
            return cached.Page;
        }

        private async Task<ExchangeDiscoveryCache.CachedPage> FetchTickerPageAsync(
            ExchangeDiscoveryCache.TickerKey key, string apiKey)
        {
            var (provider, coin, exchange, page) = key;
            var startedAt = Stopwatch.GetTimestamp();
            using var timeout = new CancellationTokenSource(ExchangeRequestBudget, _clock);
            var cancellationToken = timeout.Token;
            const string endpoint = "coins/{id}/tickers";
            var uri = $"coins/{Uri.EscapeDataString(coin)}/tickers?exchange_ids={Uri.EscapeDataString(exchange)}" +
                $"&page={page.ToString(CultureInfo.InvariantCulture)}";
            using var response = await SendWithRetryAsync(endpoint, uri, cancellationToken, (provider.Plan, apiKey),
                (startedAt, ExchangeRequestBudget), provider)
                .ConfigureAwait(false);
            var data = await ReadJsonAsync<TickerResponse>(response, endpoint, cancellationToken).ConfigureAwait(false);
            if (data.Tickers == null)
                throw new JsonException("Missing ticker list.");

            var tickers = new List<ExchangeTicker>(data.Tickers.Length);
            foreach (var row in data.Tickers)
            {
                if (string.IsNullOrWhiteSpace(row?.Market?.Identifier))
                    throw new JsonException("Missing ticker venue.");
                if (!exchange.Equals(row.Market.Identifier, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.IsNullOrWhiteSpace(row.Market.Name) || string.IsNullOrWhiteSpace(row.Base) ||
                    string.IsNullOrWhiteSpace(row.Target) || row.Last == null || row.Timestamp == null || row.IsStale == null)
                    throw new JsonException("Incomplete exchange ticker.");
                tickers.Add(new ExchangeTicker(exchange, row.Market.Name, row.Base, row.Target,
                    row.Last.Value, row.Timestamp.Value, row.IsStale.Value));
            }
            var result = new ExchangeTickerPage(coin, exchange, page, tickers.AsReadOnly());
            return new ExchangeDiscoveryCache.CachedPage(result, _clock.GetUtcNow());
        }

        private static string NormalizeTickerId(string value, string parameter)
        {
            var id = value?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(id) || id.Length > 100 || id is "." or ".." ||
                id.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.')))
                throw new ArgumentException("Provide one canonical ID of up to 100 characters.", parameter);
            return id;
        }

        private sealed record TickerResponse(TickerRow[] Tickers);
        private sealed record TickerMarket(string Identifier, string Name);
        private sealed record TickerRow(TickerMarket Market, string Base, string Target, decimal? Last,
            DateTimeOffset? Timestamp, [property: JsonPropertyName("is_stale")] bool? IsStale);
    }
}
