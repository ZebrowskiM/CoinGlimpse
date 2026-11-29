using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class ExchangeDiscoveryRouteTests
{
    [TestMethod]
    public async Task PickerCachesValidListsAndRecoversAfterAnInvalidRefresh()
    {
        var clock = new ManualClock();
        using var upstream = new ExchangeFixture();
        await using var app = await RouteFixtureHost.StartApp(upstream, clock: clock);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.AreEqual(0, upstream.Calls);

        const string route = "/api/exchanges";
        var first = await client.GetStringAsync(route);
        using var result = JsonDocument.Parse(first);
        Assert.AreEqual(clock.Now, result.RootElement.GetProperty("retrievedAt").GetDateTimeOffset());
        var exchanges = result.RootElement.GetProperty("exchanges");
        Assert.AreEqual(2, exchanges.GetArrayLength());
        Assert.AreEqual("kraken", exchanges[0].GetProperty("id").GetString());
        Assert.AreEqual("Kraken", exchanges[0].GetProperty("name").GetString());
        clock.Now = clock.Now.AddMinutes(59);
        Assert.AreEqual(first, await client.GetStringAsync(route));
        Assert.AreEqual(1, upstream.Calls);

        clock.Now = clock.Now.AddMinutes(1);
        upstream.Payload = """[{"id":"kraken"}]""";
        using var failed = await client.GetAsync(route);
        Assert.AreEqual(HttpStatusCode.BadGateway, failed.StatusCode);
        using var error = JsonDocument.Parse(await failed.Content.ReadAsStringAsync());
        Assert.AreEqual("provider_unavailable", error.RootElement.GetProperty("code").GetString());

        upstream.Payload = """[{"id":"new_market","name":"New Market"}]""";
        using var recovered = JsonDocument.Parse(await client.GetStringAsync(route));
        Assert.AreEqual(clock.Now, recovered.RootElement.GetProperty("retrievedAt").GetDateTimeOffset());
        Assert.AreEqual("new_market", recovered.RootElement.GetProperty("exchanges")[0].GetProperty("id").GetString());
        Assert.AreEqual(3, upstream.Calls);
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ExchangeFixture : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string Payload { get; set; } = """[{"id":"kraken","name":"Kraken"},{"id":"gdax","name":"Coinbase Exchange"}]""";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.AreEqual("/api/v3/exchanges/list", request.RequestUri.PathAndQuery);
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Payload) });
        }
    }
}
