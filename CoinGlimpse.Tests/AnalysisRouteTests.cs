using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class AnalysisRouteTests
{
    [TestMethod]
    public async Task DailyChartValidatesInputAlignsOverlaysAndReusesHistory()
    {
        var start = DateTimeOffset.UnixEpoch;
        var now = start.AddDays(100);
        using var upstream = new ChartFixture(start);
        await using var app = await RouteFixtureHost.StartApp(upstream, clock: new FixedClock(now));
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        const string route = "/api/coins/bitcoin/analysis";
        foreach (var query in new[] { "days=366", "days=0", "interval=hourly", "sma=0", "ema=366", "days=abc", "rsi=0", "rsi=366", "rsi=abc" })
        {
            using var invalid = await client.GetAsync(route + "?" + query);
            Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode, query);
        }
        Assert.AreEqual(0, upstream.Calls);

        using var json = JsonDocument.Parse(await client.GetStringAsync(route + "?currency=usd&days=90&interval=daily&sma=20&ema=50"));
        var body = json.RootElement;
        Assert.AreEqual("bitcoin", body.GetProperty("coinId").GetString());
        Assert.AreEqual("USD", body.GetProperty("currency").GetString());
        Assert.AreEqual("daily", body.GetProperty("interval").GetString());
        Assert.AreEqual("coingecko_aggregate", body.GetProperty("source").GetString());
        Assert.AreEqual(now, body.GetProperty("retrievedAt").GetDateTimeOffset());
        Assert.AreEqual(start.AddDays(89), body.GetProperty("latestObservationAt").GetDateTimeOffset());
        Assert.AreEqual(20, body.GetProperty("smaPeriod").GetInt32());
        Assert.AreEqual(50, body.GetProperty("emaPeriod").GetInt32());
        var points = body.GetProperty("points");
        Assert.IsFalse(body.TryGetProperty("rsi", out _));
        Assert.IsFalse(body.TryGetProperty("rsiPeriod", out _));
        Assert.AreEqual(90, points.GetArrayLength());
        for (int i = 0; i < 90; i++)
        {
            var point = points[i];
            Assert.AreEqual(start.AddDays(i), point.GetProperty("timestamp").GetDateTimeOffset());
            Assert.AreEqual(i + 1m, point.GetProperty("price").GetDecimal());
            if (i < 19) Assert.AreEqual(JsonValueKind.Null, point.GetProperty("sma").ValueKind);
            else Assert.AreEqual(i + 1m - 9.5m, point.GetProperty("sma").GetDecimal());
            if (i < 49) Assert.AreEqual(JsonValueKind.Null, point.GetProperty("ema").ValueKind);
            else
            {
                // The EMA weight 2/51 is a repeating decimal.
                var difference = point.GetProperty("ema").GetDecimal() - (i + 1m - 24.5m);
                Assert.IsTrue(Math.Abs(difference) < 1e-24m);
            }
        }
        using var changed = JsonDocument.Parse(await client.GetStringAsync(route + "?sma=2&ema=1"));
        var last = changed.RootElement.GetProperty("points")[89];
        Assert.AreEqual(89.5m, last.GetProperty("sma").GetDecimal());
        Assert.AreEqual(90m, last.GetProperty("ema").GetDecimal());
        foreach (int period in new[] { 2, 14 })
        {
            using var response = JsonDocument.Parse(await client.GetStringAsync(route + "?rsi=" + period));
            var analysis = response.RootElement;
            Assert.AreEqual(period, analysis.GetProperty("rsiPeriod").GetInt32());
            var overlay = analysis.GetProperty("rsi");
            Assert.AreEqual(points.GetArrayLength(), overlay.GetArrayLength());
            for (int i = 0; i < overlay.GetArrayLength(); i++)
            {
                Assert.AreEqual(points[i].GetProperty("timestamp").GetDateTimeOffset(),
                    overlay[i].GetProperty("timestamp").GetDateTimeOffset());
                var value = overlay[i].GetProperty("rsi");
                if (i < period) Assert.AreEqual(JsonValueKind.Null, value.ValueKind);
                else Assert.AreEqual(100m, value.GetDecimal());
            }
        }
        Assert.AreEqual(1, upstream.Calls);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ChartFixture(DateTimeOffset start) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Assert.AreEqual("/api/v3/coins/bitcoin/market_chart?vs_currency=usd&days=90&interval=daily",
                request.RequestUri.PathAndQuery);
            var prices = Enumerable.Range(0, 90).Select(i => new long[] { start.AddDays(i).ToUnixTimeMilliseconds(), i + 1 });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { prices }))
            });
        }
    }
}
