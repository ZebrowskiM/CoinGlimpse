using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class TickersRouteTests
{
    [TestMethod]
    public async Task FiltersByVenueAndReturnsOneRequestedPage()
    {
        using var upstream = new TickerFixture();
        await using var app = await RouteFixtureHost.StartApp(upstream);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        const string route = "/api/coins/BITCOIN/tickers";
        foreach (var query in new[] { "", "?exchangeId=one,two", "?exchangeId=kraken&page=0" })
        {
            using var invalid = await client.GetAsync(route + query);
            Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        Assert.AreEqual(0, upstream.Calls);

        using var body = JsonDocument.Parse(await client.GetStringAsync(route + "?exchangeId=Kraken"));
        var result = body.RootElement;
        Assert.AreEqual("bitcoin", result.GetProperty("coinId").GetString());
        Assert.AreEqual("kraken", result.GetProperty("exchangeId").GetString());
        Assert.AreEqual(1, result.GetProperty("page").GetInt32());
        var ticker = result.GetProperty("tickers").EnumerateArray().Single();
        Assert.AreEqual("kraken", ticker.GetProperty("exchangeId").GetString());
        Assert.AreEqual("Kraken", ticker.GetProperty("exchangeName").GetString());
        Assert.AreEqual("BTC", ticker.GetProperty("baseAsset").GetString());
        Assert.AreEqual("EUR", ticker.GetProperty("quoteAsset").GetString());
        Assert.AreEqual(81000.12345m, ticker.GetProperty("last").GetDecimal());
        Assert.AreEqual(DateTimeOffset.UnixEpoch, ticker.GetProperty("timestamp").GetDateTimeOffset());
        Assert.IsTrue(ticker.GetProperty("isStale").GetBoolean());

        using var second = JsonDocument.Parse(await client.GetStringAsync(route + "?exchangeId=kraken&page=2"));
        Assert.AreEqual(0, second.RootElement.GetProperty("tickers").GetArrayLength());
        Assert.AreEqual(2, upstream.Calls);
    }

    private sealed class TickerFixture : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Assert.AreEqual($"/api/v3/coins/bitcoin/tickers?exchange_ids=kraken&page={Calls}", request.RequestUri.PathAndQuery);
            var json = Calls == 1 ? """
                {"tickers":[
                  {"market":{"identifier":"other","name":"Other"}},
                  {"market":{"identifier":"kraken","name":"Kraken"},"base":"BTC","target":"EUR",
                   "last":81000.12345,"timestamp":"1970-01-01T00:00:00Z","is_stale":true}
                ]}
                """ : """{"tickers":[]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}
