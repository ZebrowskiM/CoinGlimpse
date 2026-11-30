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
public class ExchangeRateLimitRouteTests
{
    [DataTestMethod]
    [DataRow("/api/exchanges", false)]
    [DataRow("/api/exchanges", true)]
    [DataRow("/api/coins/bitcoin/tickers?exchangeId=kraken", false)]
    [DataRow("/api/coins/bitcoin/tickers?exchangeId=kraken", true)]
    public async Task OverBudgetDelayReturnsProviderGuidanceWithoutRetrying(string route, bool useDate)
    {
        var clock = new FixedClock();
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

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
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
