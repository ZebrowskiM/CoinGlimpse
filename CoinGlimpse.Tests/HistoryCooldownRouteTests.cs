using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class HistoryCooldownRouteTests
{
    private const string CachedChart = "/api/coins/bitcoin/analysis";
    private const string UncachedChart = "/api/coins/ethereum/analysis";
    private const string Watchlist = "/api/watchlist?ids=bitcoin";

    [DataTestMethod]
    [DataRow(UncachedChart, Watchlist, false)]
    [DataRow(UncachedChart, Watchlist, true)]
    [DataRow(Watchlist, UncachedChart, false)]
    public async Task ChartAndWatchlistShareCooldownOnCacheMisses(string limitedRoute, string blockedRoute, bool useDate)
    {
        var clock = new ManualClock();
        using var upstream = new MarketDataFixture();
        await using var app = await RouteFixtureHost.StartApp(upstream, maxRetryAttempts: 1, clock: clock);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(10) };
        var cachedBody = await client.GetStringAsync(CachedChart);
        Assert.AreEqual(1, upstream.Calls);

        var delay = TimeSpan.FromMinutes(2);
        var guidance = useDate
            ? new RetryConditionHeaderValue(clock.Now + delay)
            : new RetryConditionHeaderValue(delay);
        upstream.LimitNext = guidance;
        using var limited = await client.GetAsync(limitedRoute);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.AreEqual(guidance.ToString(), limited.Headers.RetryAfter?.ToString());
        Assert.AreEqual(2, upstream.Calls);

        clock.Now = clock.Now.AddSeconds(1);
        using var blocked = await client.GetAsync(blockedRoute);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.AreEqual(TimeSpan.FromSeconds(119), blocked.Headers.RetryAfter.Delta.Value);
        using var body = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync());
        Assert.AreEqual("provider_rate_limited", body.RootElement.GetProperty("code").GetString());
        Assert.AreEqual(cachedBody, await client.GetStringAsync(CachedChart));
        Assert.AreEqual(2, upstream.Calls);

        clock.Now = clock.Now.AddSeconds(119);
        using var recovered = await client.GetAsync(blockedRoute);
        Assert.AreEqual(HttpStatusCode.OK, recovered.StatusCode);
        Assert.AreEqual(3, upstream.Calls);
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MarketDataFixture : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public RetryConditionHeaderValue LimitNext { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            if (LimitNext is { } guidance)
            {
                LimitNext = null;
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                limited.Headers.RetryAfter = guidance;
                return Task.FromResult(limited);
            }

            var json = request.RequestUri.AbsolutePath switch
            {
                "/api/v3/coins/bitcoin/market_chart" or "/api/v3/coins/ethereum/market_chart" => """{"prices":[[0,10]]}""",
                "/api/v3/simple/price" => """{"bitcoin":{"usd":10,"last_updated_at":0}}""",
                _ => throw new InvalidOperationException("Unexpected fixture request.")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}
