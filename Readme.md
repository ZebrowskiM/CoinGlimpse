# CoinGlimpse

CoinGlimpse is an ASP.NET Core API for retrieving cryptocurrency data from
CoinGecko. The production integration uses a small in-house `HttpClient`
wrapper rather than a third-party CoinGecko SDK.

## Render your first chart

From the repository root, serve the sample with Python 3:

```sh
python3 -m http.server 8000 --bind 127.0.0.1 --directory samples/first-chart
```

Open <http://127.0.0.1:8000/>. The chart reads four synthetic daily prices from
a local fixture and uses zero API credits. Expand **Daily values** to see the
three-day indicators warm up. The fourth day shows a price of 13 USD, an SMA
of 13 and an EMA of 12.5.

To connect your own frontend, serve the page from the same origin as the
CoinGlimpse API (or use a local development proxy). In [chart.js](samples/first-chart/chart.js)
set `analysisUrl` to `/api/coins/bitcoin/analysis?currency=usd&days=90&interval=daily&sma=20&ema=50`.
Configure your Demo key on the backend using the CoinGecko configuration below.
Each point contains a UTC timestamp, price and nullable overlays. The daily
route accepts 1 to 365 days. Attribute live market data to
[CoinGecko](https://www.coingecko.com/en/api) in your frontend.

## Call the client from C#

With the .NET 10 SDK, run either console example from the repository root:

```sh
dotnet run --project samples/console
dotnet run --project samples/console -- --di
```

Both commands request two USD quotes in one batch. The default constructs
`CryptoManager` directly. The `--di` example resolves the typed HTTP client
through `IQuoteService` and registers the shared quote cache in the container.
The [sample code](samples/console/Program.cs) runs without an ASP.NET Core host.

The fixture handles the request in memory and returns historical synthetic prices:

```text
Synthetic fixture
bitcoin USD 42.50 (stale)
ethereum USD 12.75 (stale)
```

For an opt-in live read, set `CoinGecko__ApiKey` in your local server-side
environment and add `--live`, for example
`dotnet run --project samples/console -- --di --live`. This uses your Demo
credits. The fixture remains the default even when the variable is set.

### Verify a local package install

From the repository root, run `python3 scripts/verify-package.py` with the
.NET 10 SDK and Python 3. The script packs the client and its two project
dependencies into a temporary NuGet feed, installs the client into a fresh
console project, and checks the plain C# and DI fixture output shown above.
Restore uses NuGet.org for third-party dependencies. The temporary feed and
consumer are removed when the check finishes.

The MIT license covers CoinGlimpse software. For a frontend using live data,
credit CoinGecko and link to its API page. Check your plan's terms before
redistributing data or exposing a public proxy.
[API terms](https://www.coingecko.com/en/api_terms) · [Plans and attribution](https://www.coingecko.com/en/api/pricing)

## Supported endpoints

| CoinGlimpse route | CoinGecko route | Description |
|---|---|---|
| `GET /api/coin/list` | `/coins/list` | Returns supported coin IDs, names, and symbols. |
| `GET /api/coin?ticker=btc&currency=eur` | `/coins/{id}` | Looks up a ticker or CoinGecko ID and returns price, market cap, and volume in the selected currency. |

The `ticker` input accepts a coin ID or symbol up to 100 characters after trimming.
Matching ignores case and gives a canonical ID priority over a symbol.
If several IDs share a symbol, the route returns HTTP 409 with a body such as
`{"code":"ambiguous_symbol","candidates":["alpha-coin","beta-coin"]}`.
Retry with one of the returned IDs. C# callers receive the choices in `Crypto.CandidateIds`.
Invalid input returns HTTP 400. An unknown coin returns HTTP 404 with
`unknown_coin`. If CoinGecko fails and usable data is unavailable, both routes
return HTTP 502 with `provider_unavailable` and a generic message.

The `currency` query parameter defaults to `usd`. For example,
`GET /api/coin?ticker=btc` returns USD values, while adding
`&currency=eur` requests EUR values. The response includes a `Currency` field
(`USD`, `EUR`, etc.) so clients can label the price and related market values.
Prices are returned as decimal JSON numbers without scientific notation (for
example, `0.00001001`).
Use a 2-10 character alphanumeric CoinGecko-supported currency code. If a
currency is malformed or unavailable for that coin, the API returns a
`BadRequest` response instead of silently substituting USD.
See CoinGecko's [live list of supported currencies](https://api.coingecko.com/api/v3/simple/supported_vs_currencies).

## Build and run

The C# client targets .NET 10 LTS. The ASP.NET Core sample host targets .NET 11
and consumes the same client. Install both SDKs to run the complete fixture suite
from the repository root:

```powershell
dotnet build .\CoinGlimpse.sln
dotnet test .\CoinGlimpse.Tests\CoinGlimpse.Tests.csproj
dotnet run --project .\CoinGlimpse.API
```

Configure the API port through the usual ASP.NET Core launch settings or
environment configuration.

## CoinGecko configuration

The API uses the Demo API by default. Keep the API key out of source control;
configure it with User Secrets for local development:

```powershell
dotnet user-secrets init --project .\CoinGlimpse.API
dotnet user-secrets set "CoinGecko:ApiKey" "YOUR_KEY" --project .\CoinGlimpse.API
```

`CoinGecko:Plan` selects the authentication header:

- `Demo` uses `x-cg-demo-api-key`.
- `Pro` uses `x-cg-pro-api-key`; also set `CoinGecko:BaseUrl` to `https://pro-api.coingecko.com/api/v3/`.

Relevant settings and defaults in `CoinGlimpse.API\appsettings.json`:

| Setting | Default | Purpose |
|---|---|---|
| `CoinGecko:BaseUrl` | `https://api.coingecko.com/api/v3/` | CoinGecko API base URL. |
| `CoinGecko:Plan` | `Demo` | Selects Demo or Pro key header. |
| `CoinGecko:ListCacheDuration` | `00:10:00` | Coin-list cache lifetime. |
| `CoinGecko:ListMaxStaleDuration` | `00:30:00` | Additional time an expired catalog can be served after refresh failure. Zero disables fallback. |
| `CoinGecko:ListRefreshBackoff` | `00:01:00` | Minimum time between a failed catalog refresh and the next attempt. |
| `CoinGecko:MaxRetryAttempts` | `2` | Retries for rate-limit and server-error responses (capped at five). |
| `CoinGecko:EnableRequestLogging` | `false` | Enables routine request lifecycle and cache diagnostics. |

Coin detail requests fetch current market data. The host shares the catalog across
requests and refreshes it on demand after its lifetime expires. If a refresh
fails or returns an empty list, callers can use the previous catalog during
the configured stale window. Once that window ends, callers receive the error.
The next request after the backoff can retry, including after a failed first load.

Successful `GET /api/coin/list` responses include `CoinGlimpse-Catalog-Age-Seconds`
with whole seconds since the last successful fetch and `CoinGlimpse-Catalog-Stale`
with `true` when the catalog has passed its configured lifetime. The body is
the array of coins. These headers describe the catalog.

Only HTTPS base URLs are accepted, except loopback URLs for local development.
The client uses a 30-second timeout, disables automatic redirects, and observes
request cancellation. Retry delays honor `Retry-After` when supplied and are
capped at 30 seconds. Responses larger than 10 MB are rejected.

## Daily price history

Call `await manager.GetDailyPriceHistoryAsync("bitcoin", days: 90)` to fetch
CoinGecko aggregate prices in USD, or pass another quote currency. On a cache miss the client
makes an on-demand market-chart request with `interval=daily` and accepts
1–365 days. The result contains decimal prices in chronological order, the
provider’s original UTC observation timestamps and a separate retrieval time.
The host shares up to 128 series for five minutes by default. Set
`CoinGecko:HistoryCacheDuration` and `CoinGecko:HistoryCacheCapacity` to tune
retention (zero disables storage). Equivalent reads share a fetch and preserve
the retrieval time. Coin ID, currency, lookback, interval, provider, plan and
credential identify a series independently of any indicator settings.
These are sampled prices. The latest observation can represent a partial day.
[CoinGecko Demo market chart documentation](https://docs.coingecko.com/demo/reference/coins-id-market-chart)

### Chart endpoint

`GET /api/coins/bitcoin/analysis?currency=usd&days=90&interval=daily&sma=20&ema=50`
returns the price, SMA and EMA at each UTC timestamp in `points`. The query
values shown are the defaults. Days and both periods accept integers from
1 through 365. Only the daily interval is supported.

The response names the coin, currency and `coingecko_aggregate` source.
`latestObservationAt` is the newest provider sample (null for an empty
series). `retrievedAt` records when the backend fetched the series and stays
the same on a cache hit. An intraday tail can be the newest sample even
while its daily overlays are null.

A cached chart remains available during a provider cooldown. On a cache miss,
history shares the watchlist and exchange cooldown for the same provider, plan
and credential. If a rate-limit retry cannot fit the 30-second history request
budget, the route returns HTTP 429 with `provider_rate_limited` and `Retry-After`.
Subsequent misses return the remaining wait without contacting CoinGecko.

### Daily moving averages

Call `await manager.GetDailyAnalysisAsync("bitcoin", days: 90, smaPeriod: 20, emaPeriod: 50)`.
Each point retains the original UTC timestamp and price. Both averages use
consecutive, unique midnight UTC samples up to the series retrieval time.
Intraday points (including a partial-day tail), duplicate midnight samples and
future observations retain their prices with null overlays. A missing or
ambiguous midnight restarts both warm-up periods on the next eligible day.

Periods are independently selectable from 1 to 365. The SMA is the mean of
the most recent N eligible prices. The EMA starts with the first N prices’
arithmetic mean and then adds `2 / (N + 1) × (price − previous EMA)` to the
previous EMA. Each overlay is null during its own warm-up. Changing periods
reuses the cached series within its TTL.

## Watchlist quotes

Call `GET /api/watchlist?ids=bitcoin,ethereum&currency=usd` with one to 50
comma-separated CoinGecko IDs from `/api/coin/list`. Currency defaults to USD.
The response contains `currency`, `retrievedAt`, and an array of `quotes` with
`coinId`, `price`, and `providerUpdatedAt`. Missing prices and provider timestamps
are returned as null, and cached responses retain their original retrieval time.
Invalid input returns HTTP 400. Provider rate limits return HTTP 429 and other
provider failures return HTTP 502. Watchlist upstream calls have a ten-second
budget, including retry delays. CoinGlimpse honors both forms of CoinGecko's
`Retry-After` header. When a rate-limit delay does not fit the remaining
budget, the API returns HTTP 429 promptly and forwards the retry guidance.

Each quote includes `isStale`. It becomes true when the provider price reaches
`CoinGecko:QuoteMaxAge` (five minutes by default), including on cache hits.
A missing price or a missing or future provider timestamp yields null.
The .NET meter `CoinGlimpse.Watchlist` exposes `watchlist.upstream.requests`
(including retries), `watchlist.cache.hits`, and `watchlist.upstream.rate_limits`
(one per upstream HTTP 429). These counters have no credential or coin ID tags.

### Watchlist quote cache

`CryptoManager.GetQuotesAsync` caches equivalent ID sets per currency, CoinGecko
base URL, plan, and key. The ASP.NET Core host shares the cache across requests.
Directly constructed managers use their own cache unless given a shared one.
`CoinGecko:QuoteCacheDuration` defaults to `00:01:00` and
`CoinGecko:QuoteCacheCapacity` defaults to 128 batches. Set either to zero to
disable caching. Reads refresh on demand after expiry and keep the original
retrieval timestamp on cache hits. Concurrent equivalent misses share one fetch.
Cancelling a caller ends its wait. A provider 429 pauses new watchlist fetches
across batches using the same provider, plan and credential in this process.
Cached quotes remain available. Without retry guidance the pause is one second.
Retries reserve at least one second of the budget for the next attempt.

The sample host has no per-client rate limit. Different ID sets can spend
credits from the same key. Before sharing a deployment, authenticate callers
and enforce per-client quotas at the host or gateway. A successful empty
provider result uses the normal short cache lifetime and returns null prices.

## Logging

The wrapper uses the application-provided `ILogger`. Set
`CoinGecko:EnableRequestLogging` to `true` to log request starts/completions,
HTTP method, endpoint template, attempt/status, elapsed time, response content
length, and the number of coins loaded on refresh. It defaults to
`false`; with it disabled, routine request logs and timing measurements are
skipped. Warnings and errors (including retry details) are still logged.

The wrapper does not log API keys, full request URLs/query strings, or response
bodies. `Logging:LogLevel` continues to control the emitted levels; for example,
request lifecycle details are logged at Information.

## Performance benchmarks

`CoinGlimpse.Benchmarks` compares cold list and coin lookups with the former
`CoinGeckoAsyncApi` 1.5.0 client. The old package is referenced only by the
benchmark project; it is not a production dependency. The benchmarks also
measure cached coin-list calls; coin-detail lookups are always cold because
prices are not cached. A deterministic local HTTP handler avoids network
variation and API rate limits.

Run the benchmark suite in Release mode:

```powershell
dotnet run -c Release --project .\CoinGlimpse.Benchmarks -- --filter "*CoinListBenchmarks*" "*CoinDetailBenchmarks*"
```

BenchmarkDotNet writes reports to `BenchmarkDotNet.Artifacts\results` at the
repository root. Generated benchmark reports and benchmark build outputs are
ignored by Git. Compare measurements on the same machine, runtime, and build
configuration. The local handler measures client-side request setup, JSON
parsing, mapping, and caching; it does not measure real network latency.

## Daily RSI

Add `rsi=14` to the chart request, for example
`GET /api/coins/bitcoin/analysis?days=90&rsi=14`. The response adds
`rsiPeriod` and an `rsi` array. Each entry contains a UTC `timestamp` aligned
with the corresponding price point and an `rsi` number or null during warm-up
or on ineligible observations. Omit the parameter for the original chart response.
Periods from 1 through 365 use the same cached price history.

Call `history.CalculateRsi(period: 14)` on a `DailyPriceHistory` returned by
`GetDailyPriceHistoryAsync` with `using CoinGlimpse.External.Crypto;`.
The calculation uses the prices already in memory. Each result has the
corresponding observation timestamp and a nullable RSI from 0 to 100.

A period of 14 needs 15 consecutive eligible UTC-midnight prices. The first
value uses the average gains and losses over 14 changes. Later changes use
Wilder smoothing with weight 1/14. An all-gain window yields 100, an all-loss
window yields 0, and a flat seed yields 50. Intraday, duplicate-midnight, and
future observations have null RSI. A missing eligible day restarts warm-up.

## Current tickers by exchange

Populate a venue picker with `GET /api/exchanges` or
`CryptoManager.GetExchangesAsync()`. The result contains a `retrievedAt` timestamp
and an `exchanges` array of `{ "id": "kraken", "name": "Kraken" }` entries.
Use the name for display and pass the ID to the ticker route.

The exchange list loads on demand. The sample host shares equivalent reads for
one hour across requests, scoped by provider, plan, and API key. Configure
`CoinGecko:ExchangeListCacheDuration` and `CoinGecko:ExchangeListCacheCapacity`
(default 32 provider/credential combinations) to adjust retention.

`GET /api/coins/bitcoin/tickers?exchangeId=kraken&page=1` requests one page for
one CoinGecko coin ID and exchange ID. The page defaults to 1. Request the next
page explicitly to read more pairs. An empty ticker list is a successful read.

Ticker pages are cached on demand for 60 seconds, with up to 128 entries in the
sample host. Configure `CoinGecko:TickerCacheDuration` and
`CoinGecko:TickerCacheCapacity` to change these defaults. Requests for the same
normalized coin ID, exchange ID, and page share a fetch within the same provider,
plan, and API credential. Each cached row retains its original provider timestamp
and stale flag.

Each ticker includes the venue ID and name, base and quote assets, decimal last
price in the pair's quote asset, provider timestamp, and provider stale flag.
The analysis endpoint continues to use aggregate CoinGecko prices across venues.
C# callers can use `GetExchangeTickersAsync("bitcoin", "kraken", page: 1)`.

## License and citation

The original CoinGlimpse code and documentation are available under the
[MIT License](LICENSE). See [NOTICE](NOTICE) for attribution. Third-party
dependencies retain their own licenses. Use of CoinGecko data is governed by
[CoinGecko’s API terms](https://www.coingecko.com/en/api_terms).

If you use CoinGlimpse in a paper, notebook, or research dataset, please cite
the software and link to its repository. A suggested citation is:

> Zebrowski, M. *CoinGlimpse* [Computer software]. https://github.com/ZebrowskiM/CoinGlimpse

For reproducibility, include the release tag or commit SHA you used. GitHub’s
**Cite this repository** button provides APA and BibTeX citations from
[CITATION.cff](CITATION.cff).
