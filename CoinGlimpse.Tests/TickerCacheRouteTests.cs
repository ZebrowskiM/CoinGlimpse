using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CoinGlimpse.External.Crypto;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class TickerCacheRouteTests
{
    [TestMethod]
    public async Task PagesAreScopedByCoinVenuePageAndCredentialAndExpireOnDemand()
    {
        var clock = new ManualClock();
        using var upstream = new MarketFixture();
        await using var app = await RouteFixtureHost.StartApp(upstream, clock: clock);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var options = app.Services.GetRequiredService<IOptions<CoinGeckoOptions>>().Value;
        options.TickerCacheDuration = TimeSpan.FromSeconds(10);
        const string first = "/api/coins/bitcoin/tickers?exchangeId=kraken";
        Assert.AreEqual(1m, await ReadLastAsync(client, first));
        clock.Now = clock.Now.AddSeconds(9);
        Assert.AreEqual(1m, await ReadLastAsync(client, "/api/coins/BITCOIN/tickers?exchangeId=KRAKEN&page=1"));
        Assert.AreEqual(2m, await ReadLastAsync(client, first + "&page=2"));
        Assert.AreEqual(3m, await ReadLastAsync(client, "/api/coins/bitcoin/tickers?exchangeId=gdax"));
        Assert.AreEqual(4m, await ReadLastAsync(client, "/api/coins/ethereum/tickers?exchangeId=kraken"));
        Assert.AreEqual(1m, await ReadLastAsync(client, first));
        options.ApiKey = "second-fixture";
        Assert.AreEqual(5m, await ReadLastAsync(client, first));
        options.ApiKey = "fixture";
        Assert.AreEqual(1m, await ReadLastAsync(client, first));
        clock.Now = clock.Now.AddSeconds(1);
        Assert.AreEqual(6m, await ReadLastAsync(client, first));
        Assert.AreEqual(2m, await ReadLastAsync(client, first + "&page=2"));
        Assert.AreEqual(6, upstream.Calls);
    }

    [TestMethod]
    public async Task CapacityBoundsRetainedPagesAndFailedFetchIsRetried()
    {
        using var upstream = new MarketFixture();
        await using var app = await RouteFixtureHost.StartApp(upstream);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        app.Services.GetRequiredService<IOptions<CoinGeckoOptions>>().Value.TickerCacheCapacity = 1;
        const string first = "/api/coins/bitcoin/tickers?exchangeId=kraken";
        Assert.AreEqual(1m, await ReadLastAsync(client, first));
        upstream.FailNext = true;
        using var failed = await client.GetAsync(first + "&page=2");
        Assert.AreEqual(HttpStatusCode.BadGateway, failed.StatusCode);
        Assert.AreEqual(1m, await ReadLastAsync(client, first));
        Assert.AreEqual(3m, await ReadLastAsync(client, first + "&page=2"));
        Assert.AreEqual(4m, await ReadLastAsync(client, first));
        Assert.AreEqual(4, upstream.Calls);
    }

    private static async Task<decimal> ReadLastAsync(HttpClient client, string route)
    {
        using var page = JsonDocument.Parse(await client.GetStringAsync(route));
        return page.RootElement.GetProperty("tickers")[0].GetProperty("last").GetDecimal();
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MarketFixture : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public bool FailNext { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            if (FailNext)
            {
                FailNext = false;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }

            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(request.RequestUri.Query);
            var venue = query["exchange_ids"].Single();
            var row = new { market = new { identifier = venue, name = venue }, @base = "BTC", target = "USD",
                last = Calls, timestamp = DateTimeOffset.UnixEpoch, is_stale = false };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { tickers = new[] { row } }))
            });
        }
    }
}
