using System;
using System.Collections.Generic;

namespace CoinGlimpse.External.Crypto
{
    public sealed record DailyRsiPoint(DateTimeOffset Timestamp, decimal? Rsi);

    public static class DailyRsi
    {
        public static IReadOnlyList<DailyRsiPoint> CalculateRsi(this DailyPriceHistory history, int period = 14)
        {
            ArgumentNullException.ThrowIfNull(history);
            if (period is < 1 or > 365)
                throw new ArgumentOutOfRangeException(nameof(period), "Use a period between 1 and 365 daily changes.");

            var points = new DailyRsiPoint[history.Prices.Count];
            PriceObservation previous = null;
            int changes = 0;
            decimal gain = 0, loss = 0;
            for (int i = 0; i < points.Length; i++)
            {
                var current = history.Prices[i];
                decimal? rsi = null;
                if (history.IsEligibleDailyObservation(i))
                {
                    if (previous == null || current.Timestamp - previous.Timestamp != TimeSpan.FromDays(1))
                    {
                        changes = 0;
                        gain = loss = 0;
                    }
                    else
                    {
                        var change = current.Price - previous.Price;
                        var up = Math.Max(0m, change);
                        var down = Math.Max(0m, -change);
                        // The first period changes seed the mean. Later changes use Wilder's weight.
                        var divisor = Math.Min(++changes, period);
                        gain += (up - gain) / divisor;
                        loss += (down - loss) / divisor;
                        if (changes >= period)
                            rsi = gain == 0 && loss == 0 ? 50m : gain / (gain + loss) * 100m;
                    }
                    previous = current;
                }
                points[i] = new(current.Timestamp, rsi);
            }
            return Array.AsReadOnly(points);
        }
    }
}
