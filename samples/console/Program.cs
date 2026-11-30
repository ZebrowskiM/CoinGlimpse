using System.Globalization;
using CoinGlimpse.External.Crypto;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

if (args.Any(arg => arg is not ("--di" or "--live")))
{
    Console.Error.WriteLine("Usage: ConsoleQuickstart [--di] [--live]");
    return 2;
}

bool live = args.Contains("--live");
var options = new CoinGeckoOptions();
if (live)
{
    options.ApiKey = Environment.GetEnvironmentVariable("CoinGecko__ApiKey");
    if (string.IsNullOrWhiteSpace(options.ApiKey))
    {
        Console.Error.WriteLine("Set CoinGecko__ApiKey to your Demo key before using --live.");
        return 2;
    }
}

Console.WriteLine(live ? "Market data from CoinGecko" : "Synthetic fixture");
if (args.Contains("--di"))
{
    var services = new ServiceCollection();
    services.AddSingleton(Options.Create(options));
    services.AddSingleton(TimeProvider.System);
    services.AddSingleton<CoinQuoteCache>();
    services.AddHttpClient<IQuoteService, CryptoManager>()
        .ConfigurePrimaryHttpMessageHandler(() => CreateHandler(live));

    using var provider = services.BuildServiceProvider();
    await PrintQuotesAsync(provider.GetRequiredService<IQuoteService>());
}
else
{
    using var http = new HttpClient(CreateHandler(live));
    var client = new CryptoManager(http, NullLogger<CryptoManager>.Instance, Options.Create(options));
    await PrintQuotesAsync(client);
}
return 0;

static HttpMessageHandler CreateHandler(bool live) => live
    ? new SocketsHttpHandler { AllowAutoRedirect = false }
    : new QuoteFixture();

static async Task PrintQuotesAsync(IQuoteService client)
{
    var batch = await client.GetQuotesAsync(["bitcoin", "ethereum"], "usd");
    foreach (var quote in batch.Quotes)
    {
        var price = quote.Price?.ToString("0.00", CultureInfo.InvariantCulture) ?? "unavailable";
        var freshness = quote.IsStale switch { true => "stale", false => "current", null => "unknown age" };
        Console.WriteLine($"{quote.CoinId} {batch.Currency} {price} ({freshness})");
    }
}
