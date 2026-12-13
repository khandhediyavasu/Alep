using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.Tests.Helpers;

public class ServiceStatusCalculatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    [Theory]
    [InlineData(-200, ServiceStatus.Expired)]
    [InlineData(-1, ServiceStatus.Expired)]
    [InlineData(0, ServiceStatus.ExpiringSoon)]   // "valid upto" today: still valid
    [InlineData(1, ServiceStatus.ExpiringSoon)]
    [InlineData(30, ServiceStatus.ExpiringSoon)]  // threshold is inclusive
    [InlineData(31, ServiceStatus.Active)]
    [InlineData(730, ServiceStatus.Active)]
    public void GetStatus_uses_inclusive_expiry_and_30_day_threshold(int offset, ServiceStatus expected)
    {
        var expiry = Today.AddDays(offset);

        Assert.Equal(offset, ServiceStatusCalculator.DaysRemaining(expiry, Today));
        Assert.Equal(expected, ServiceStatusCalculator.GetStatus(expiry, Today, expiringSoonDays: 30));
    }

    [Fact]
    public void DaysRemaining_spans_month_and_year_boundaries()
    {
        Assert.Equal(20, ServiceStatusCalculator.DaysRemaining(new DateOnly(2026, 12, 31), Today));
        Assert.Equal(52, ServiceStatusCalculator.DaysRemaining(new DateOnly(2027, 2, 1), Today));
    }

    /// <summary>The date range used for SQL filtering must agree with the status calculation for every date.</summary>
    [Theory]
    [InlineData(ServiceStatus.Expired)]
    [InlineData(ServiceStatus.ExpiringSoon)]
    [InlineData(ServiceStatus.Active)]
    public void GetExpiryRange_matches_GetStatus(ServiceStatus status)
    {
        var (from, to) = ServiceStatusCalculator.GetExpiryRange(status, Today, 30);

        for (var offset = -60; offset <= 60; offset++)
        {
            var date = Today.AddDays(offset);
            var inRange = (from is null || date >= from) && (to is null || date <= to);
            var hasStatus = ServiceStatusCalculator.GetStatus(date, Today, 30) == status;
            Assert.True(inRange == hasStatus, $"offset {offset}: inRange={inRange}, hasStatus={hasStatus}");
        }
    }

    [Fact]
    public void MostUrgent_prefers_expired_then_expiring_soon()
    {
        Assert.Equal(ServiceStatus.Active, ServiceStatusCalculator.MostUrgent([]));
        Assert.Equal(ServiceStatus.Active, ServiceStatusCalculator.MostUrgent([ServiceStatus.Active]));
        Assert.Equal(ServiceStatus.ExpiringSoon,
            ServiceStatusCalculator.MostUrgent([ServiceStatus.Active, ServiceStatus.ExpiringSoon]));
        Assert.Equal(ServiceStatus.Expired,
            ServiceStatusCalculator.MostUrgent([ServiceStatus.ExpiringSoon, ServiceStatus.Expired, ServiceStatus.Active]));
    }

    [Fact]
    public void ToLabel_returns_display_text() =>
        Assert.Equal("Expiring Soon", ServiceStatusCalculator.ToLabel(ServiceStatus.ExpiringSoon));
}
