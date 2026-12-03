using Reservations.Domain.Common;
using Reservations.Domain.Exceptions;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>Rule 4: not in the past and at most 30 days ahead, measured with a fake clock.</summary>
public class BookingWindowRuleTests
{
    private static DateTime Now => ChainTime.Now(Clock());

    [Fact]
    public void FakeClock_IsReadInKyivTime()
    {
        Assert.Equal(new DateTime(2026, 6, 10, 12, 0, 0), Now);
    }

    [Fact]
    public void StartInThePast_Throws()
    {
        var ex = Assert.Throws<BusinessRuleException>(() => Book(Now.AddMinutes(-1)));

        Assert.Contains("past", ex.Message);
    }

    [Fact]
    public void StartExactlyNow_IsAccepted()
    {
        Assert.Equal(Now, Book(Now).StartsAt);
    }

    [Fact]
    public void StartExactlyThirtyDaysAhead_IsAccepted()
    {
        Assert.Equal(Now.AddDays(30), Book(Now.AddDays(30)).StartsAt);
    }

    [Fact]
    public void StartThirtyDaysAndOneMinuteAhead_Throws()
    {
        var ex = Assert.Throws<BusinessRuleException>(() => Book(Now.AddDays(30).AddMinutes(1)));

        Assert.Contains("30 days", ex.Message);
    }

    [Fact]
    public void ClockMovingForward_TurnsAFutureStartIntoThePast()
    {
        var clock = Clock();
        var start = Now.AddHours(1);
        clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromMinutes(1)));

        Assert.Throws<BusinessRuleException>(() => Book(start, clock: clock));
    }
}
