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
    [Route("api/exchanges")]
    public sealed class ExchangesController(CryptoManager manager) : ControllerBase
    {
        [HttpGet]
        public async Task<ActionResult<ExchangeList>> Get(CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await manager.GetExchangesAsync(cancellationToken));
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
