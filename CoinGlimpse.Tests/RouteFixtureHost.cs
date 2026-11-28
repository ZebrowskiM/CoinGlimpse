using System;
using System.Net.Http;
using System.Threading.Tasks;
using CoinGlimpse;
using CoinGlimpse.External.Crypto;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

internal static class RouteFixtureHost
{
    internal static async Task<WebApplication> StartApp(HttpMessageHandler upstream, int maxRetryAttempts = 0, TimeProvider clock = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["CoinGecko:ApiKey"] = "fixture";
        builder.Configuration["CoinGecko:MaxRetryAttempts"] = maxRetryAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture);
        new Startup(builder.Configuration).ConfigureServices(builder.Services);
        if (clock != null)
            builder.Services.AddSingleton(clock);
        builder.Services.AddControllers().AddApplicationPart(typeof(Startup).Assembly);
        builder.Services.AddHttpClient(nameof(ICryptoManager)).ConfigurePrimaryHttpMessageHandler(() => upstream);
        var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }
}
