# CoinGlimpse roadmap

CoinGlimpse gives frontend developers chart-ready market data and local technical indicators with one server-side CoinGecko Demo key. C# consumers can call the client directly. The [developer quickstart](Readme.md) includes a chart that runs from fixtures without a key.

## Delivered on `master`

| Milestone | What a developer can rely on | Issue and merged PR |
| --- | --- | --- |
| Catalog and lookup | List and detail requests share an on-demand catalog. An exact coin ID wins over a symbol, and an ambiguous symbol returns candidates. USD remains the default. | [#12](https://github.com/ZebrowskiM/CoinGlimpse/issues/12) · [#17](https://github.com/ZebrowskiM/CoinGlimpse/pull/17) |
| Batched watchlist | Ten coin IDs share one upstream price request. An equivalent read within the cache lifetime costs zero additional calls. Each quote reports missing or stale data. | [#13](https://github.com/ZebrowskiM/CoinGlimpse/issues/13) · [#19](https://github.com/ZebrowskiM/CoinGlimpse/pull/19) |
| Daily price history | One analysis request returns aggregate prices, SMA and EMA on a UTC timeline. Changing indicator periods reuses cached prices. | [#14](https://github.com/ZebrowskiM/CoinGlimpse/issues/14) · [#20](https://github.com/ZebrowskiM/CoinGlimpse/pull/20) |
| Exchange selection | A frontend can list venues and page through current tickers for a coin on one exchange. Discovery and ticker requests share the provider cooldown for the same credential. | [#15](https://github.com/ZebrowskiM/CoinGlimpse/issues/15) · [#22](https://github.com/ZebrowskiM/CoinGlimpse/pull/22), [#23](https://github.com/ZebrowskiM/CoinGlimpse/issues/23) · [#24](https://github.com/ZebrowskiM/CoinGlimpse/pull/24) |
| Developer quickstart | Developers can render a fixture-backed chart or use the .NET 10 client directly. CI builds the .NET 11 sample host and exercises the quickstarts from a clean local package install. | [#16](https://github.com/ZebrowskiM/CoinGlimpse/issues/16) · [#25](https://github.com/ZebrowskiM/CoinGlimpse/pull/25) |

## Follow-up work

The daily Wilder RSI proposal adds an optional overlay calculated from the same cached prices used for SMA and EMA. Its acceptance criteria and implementation are in [issue #26](https://github.com/ZebrowskiM/CoinGlimpse/issues/26) and [PR #27](https://github.com/ZebrowskiM/CoinGlimpse/pull/27).

Use the [delivery tracker](https://github.com/ZebrowskiM/CoinGlimpse/issues/18) for current priorities and review status. NuGet publication and hosted deployment each require a separate release decision.
