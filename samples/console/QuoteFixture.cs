using System.Net;
using System.Text;

internal sealed class QuoteFixture : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (request.Method != HttpMethod.Get || request.RequestUri?.AbsolutePath != "/api/v3/simple/price")
            throw new InvalidOperationException("The console fixture only supports GET /api/v3/simple/price.");

        const string json = """
            {
              "bitcoin": {"usd": 42.50, "last_updated_at": 1704067200},
              "ethereum": {"usd": 12.75, "last_updated_at": 1704067200}
            }
            """;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
    }
}
