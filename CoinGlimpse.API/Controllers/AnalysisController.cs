using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CoinGlimpse.External.Crypto;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CoinGlimpse.Controllers
{
    [ApiController]
    [Route("api/coins/{coinId}/analysis")]
    public sealed class AnalysisController(CryptoManager manager) : ControllerBase
    {
        [HttpGet]
        public async Task<ActionResult<DailyPriceAnalysis>> Get(string coinId, [FromQuery] string currency = "usd",
            [FromQuery] int days = 90, [FromQuery] string interval = "daily", [FromQuery] int sma = 20,
            [FromQuery] int ema = 50, CancellationToken cancellationToken = default, [FromQuery] int? rsi = null)
        {
            if (!string.Equals(interval?.Trim(), "daily", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { code = "invalid_analysis", message = "The supported interval is daily." });

            try
            {
                return Ok(await manager.GetDailyAnalysisAsync(coinId, days, sma, ema, currency, rsi, cancellationToken));
            }
            catch (ArgumentException ex) when (ex.ParamName is "days" or "currency" or "coinId" or "smaPeriod" or "emaPeriod" or "rsiPeriod")
            {
                return BadRequest(new { code = "invalid_analysis", message = ex.Message });
            }
            catch (CoinGeckoApiException ex) when (ex.StatusCode == StatusCodes.Status404NotFound)
            {
                return NotFound(new { code = "coin_not_found" });
            }
            catch (CoinGeckoApiException ex) when (ex.StatusCode == StatusCodes.Status429TooManyRequests)
            {
                if (ex.RetryAfter != null)
                    Response.Headers["Retry-After"] = ex.RetryAfter.ToString();
                return StatusCode(StatusCodes.Status429TooManyRequests, new { code = "provider_rate_limited" });
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                ex is CoinGeckoApiException or HttpRequestException or IOException or JsonException
                    or InvalidOperationException or OperationCanceledException)
            {
                return StatusCode(StatusCodes.Status502BadGateway, new { code = "provider_unavailable" });
            }
        }
    }
}
