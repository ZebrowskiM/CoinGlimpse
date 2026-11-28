using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CoinGlimpse.External.Crypto
{
    public sealed record DailyIndicatorPoint(DateTimeOffset Timestamp, decimal Price, decimal? Sma, decimal? Ema);

    public sealed record DailyPriceAnalysis(string CoinId, string Currency, DateTimeOffset RetrievedAt,
        int SmaPeriod, int EmaPeriod, IReadOnlyList<DailyIndicatorPoint> Points)
    {
        public string Source => "coingecko_aggregate";
        public string Interval => "daily";
        public DateTimeOffset? LatestObservationAt => Points.Count == 0 ? null : Points[^1].Timestamp;
    }

    public partial class CryptoManager
    {
        public async Task<DailyPriceAnalysis> GetDailyAnalysisAsync(string coinId, int days, int smaPeriod,
            int emaPeriod, string currency = "usd", CancellationToken cancellationToken = default)
        {
            if (smaPeriod is < 1 or > 365)
                throw new ArgumentOutOfRangeException(nameof(smaPeriod));
            if (emaPeriod is < 1 or > 365)
                throw new ArgumentOutOfRangeException(nameof(emaPeriod));

            var history = await GetDailyPriceHistoryAsync(coinId, days, currency, cancellationToken).ConfigureAwait(false);
            var prices = history.Prices;
            var points = new DailyIndicatorPoint[prices.Count];
            var window = new Queue<decimal>();
            var weight = 2m / (emaPeriod + 1);
            decimal? ema = null;
            decimal seedSum = 0;
            int consecutive = 0;
            DateTimeOffset? previous = null;

            for (int i = 0; i < prices.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (time, price) = prices[i];
                points[i] = new(time, price, null, null);
                if (time.TimeOfDay != TimeSpan.Zero || time > history.RetrievedAt)
                    continue;
                if ((i > 0 && prices[i - 1].Timestamp == time) ||
                    (i + 1 < prices.Count && prices[i + 1].Timestamp == time))
                    continue;

                if (time - previous != TimeSpan.FromDays(1))
                {
                    window.Clear();
                    consecutive = 0;
                    seedSum = 0;
                    ema = null;
                }
                previous = time;
                consecutive++;
                window.Enqueue(price);
                if (window.Count > smaPeriod)
                    window.Dequeue();
                decimal? sma = window.Count == smaPeriod ? window.Average() : null;

                if (consecutive <= emaPeriod)
                {
                    seedSum += price;
                    if (consecutive == emaPeriod)
                        ema = seedSum / emaPeriod;
                }
                else
                    ema += weight * (price - ema);

                points[i] = new(time, price, sma, ema);
            }
            return new(history.CoinId, history.Currency, history.RetrievedAt, smaPeriod, emaPeriod,
                Array.AsReadOnly(points));
        }
    }
}
