using System;
using System.Linq;
using CoinGlimpse.External.Crypto;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class DailyRsiTests
{
    private static PriceObservation Day(int day, decimal price) =>
        new(DateTimeOffset.UnixEpoch.AddDays(day), price);

    private static DailyPriceHistory History(params PriceObservation[] prices) =>
        new("fixture", "USD", DateTimeOffset.UnixEpoch.AddDays(10), prices);

    [TestMethod]
    public void SeedsFromChangesThenSmoothsGainsAndLosses()
    {
        var series = History(Day(0, 10), Day(1, 12), Day(2, 10), Day(3, 13));
        var points = series.CalculateRsi(2);
        CollectionAssert.AreEqual(series.Prices.Select(p => p.Timestamp).ToArray(),
            points.Select(p => p.Timestamp).ToArray());
        CollectionAssert.AreEqual(new decimal?[] { null, null, 50m, 80m }, points.Select(p => p.Rsi).ToArray());
    }

    [DataTestMethod]
    [DataRow(1, 100)]
    [DataRow(-1, 0)]
    [DataRow(0, 50)]
    public void HandlesOneSidedAndFlatWindows(int change, int expected)
    {
        var series = History(Day(0, 10), Day(1, 10 + change), Day(2, 10 + 2 * change));
        Assert.AreEqual((decimal)expected, series.CalculateRsi(2)[2].Rsi.Value);
    }

    [TestMethod]
    public void IgnoresIntradayDuplicateAndFutureRowsAndRestartsAfterGaps()
    {
        var series = History(Day(0, 10), new(DateTimeOffset.UnixEpoch.AddHours(4), 99),
            Day(1, 11), Day(2, 20), Day(2, 18), Day(3, 12), Day(4, 11),
            Day(8, 10), Day(9, 11), Day(11, 18));
        var values = series.CalculateRsi(1).Select(p => p.Rsi).ToArray();
        CollectionAssert.AreEqual(new decimal?[] { null, null, 100, null, null, null, 0, null, 100, null }, values);
    }

    [TestMethod]
    public void RejectsInvalidPeriods()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => History().CalculateRsi(0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => History().CalculateRsi(366));
    }
}
