using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CoinGlimpse.External.Crypto;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class ExchangeRateLimitRouteTests
{
    [DataTestMethod]
    [DataRow("/api/exchanges", false)]
    [DataRow("/api/exchanges", true)]
    [DataRow("/api/coins/bitcoin/tickers?exchangeId=kraken", false)]
    [DataRow("/api/coins/bitcoin/tickers?exchangeId=kraken", true)]
    public async Task OverBudgetDelayReturnsProviderGuidanceWithoutRetrying(string route, bool useDate)
    {
        var clock = new ManualClock();
        var delay = TimeSpan.FromMinutes(2);
        var guidance = useDate
            ? new RetryConditionHeaderValue(clock.GetUtcNow() + delay)
            : new RetryConditionHeaderValue(delay);
        using var upstream = new RateLimitedFixture(guidance);
        await using var app = await RouteFixtureHost.StartApp(upstream, maxRetryAttempts: 1, clock: clock);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        using var response = await client.GetAsync(route).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.AreEqual(guidance.ToString(), response.Headers.RetryAfter?.ToString());
        using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual("provider_rate_limited", error.RootElement.GetProperty("code").GetString());
        Assert.AreEqual(1, upstream.Calls);
    }

    [TestMethod]
    public async Task DiscoveryCooldownProtectsTickerMissesUntilExpiryForTheSameKey()
    {
        var clock = new ManualClock();
        using var upstream = new DiscoveryLimitFixture();
        await using var app = await RouteFixtureHost.StartApp(upstream, clock: clock);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var options = app.Services.GetRequiredService<IOptions<CoinGeckoOptions>>().Value;
        const string cached = "/api/coins/bitcoin/tickers?exchangeId=kraken";
        const string miss = cached + "&page=2";
        var cachedBody = await client.GetStringAsync(cached);
        var warmupCalls = upstream.Calls;

        using var discovery = await client.GetAsync("/api/exchanges");
        Assert.AreEqual(HttpStatusCode.TooManyRequests, discovery.StatusCode);
        Assert.AreEqual(TimeSpan.FromSeconds(30), discovery.Headers.RetryAfter.Delta.Value);
        clock.Now = clock.Now.AddSeconds(1);
        using var limited = await client.GetAsync(miss);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.AreEqual(TimeSpan.FromSeconds(29), limited.Headers.RetryAfter.Delta.Value);
        Assert.AreEqual(cachedBody, await client.GetStringAsync(cached));
        Assert.AreEqual(warmupCalls + 1, upstream.Calls);

        var originalKey = options.ApiKey;
        options.ApiKey = "another-fixture-key";
        using var independent = await client.GetAsync(miss);
        Assert.AreEqual(HttpStatusCode.OK, independent.StatusCode);
        Assert.AreEqual(warmupCalls + 2, upstream.Calls);

        options.ApiKey = originalKey;
        clock.Now = clock.Now.AddSeconds(29);
        using var recovered = await client.GetAsync(miss);
        Assert.AreEqual(HttpStatusCode.OK, recovered.StatusCode);
        Assert.AreEqual(warmupCalls + 3, upstream.Calls);
    }

    private sealed class DiscoveryLimitFixture : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            if (request.RequestUri.AbsolutePath.EndsWith("/exchanges/list", StringComparison.Ordinal))
            {
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                limited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
                return Task.FromResult(limited);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"tickers":[]}""")
            });
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class RateLimitedFixture(RetryConditionHeaderValue guidance) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = guidance;
            return Task.FromResult(response);
        }
    }
}
