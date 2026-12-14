using System.Globalization;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Tests;

public class RestaurantTests
{
    private static Restaurant Create(string open, string close) =>
        Restaurant.Create("Smak Kyiv", "Khreshchatyk 1", TimeOnly.Parse(open, CultureInfo.InvariantCulture), TimeOnly.Parse(close, CultureInfo.InvariantCulture));

    [Fact]
    public void Create_SameDayHours_StoresValuesAndDoesNotCloseAfterMidnight()
    {
        var restaurant = Create("10:00", "23:00");

        Assert.Equal("Smak Kyiv", restaurant.Name);
        Assert.Equal("Khreshchatyk 1", restaurant.Address);
        Assert.Equal(new TimeOnly(10, 0), restaurant.OpenTime);
        Assert.Equal(new TimeOnly(23, 0), restaurant.CloseTime);
        Assert.False(restaurant.ClosesAfterMidnight);
        Assert.Equal(TimeSpan.FromHours(13), restaurant.OpeningDuration);
    }

    [Fact]
    public void Create_OvernightHours_IsAcceptedAndClosesAfterMidnight()
    {
        var restaurant = Create("18:00", "02:00");

        Assert.True(restaurant.ClosesAfterMidnight);
        Assert.Equal(TimeSpan.FromHours(8), restaurant.OpeningDuration);
    }

    [Fact]
    public void Create_CloseAtMidnight_ClosesAfterMidnight()
    {
        var restaurant = Create("12:00", "00:00");

        Assert.True(restaurant.ClosesAfterMidnight);
        Assert.Equal(TimeSpan.FromHours(12), restaurant.OpeningDuration);
    }

    [Fact]
    public void Create_EqualOpenAndClose_IsOpenAroundTheClock()
    {
        var restaurant = Create("09:00", "09:00");

        Assert.Equal(TimeSpan.FromDays(1), restaurant.OpeningDuration);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankName_Throws(string name)
    {
        Assert.Throws<BusinessRuleException>(() =>
            Restaurant.Create(name, "Addr", new TimeOnly(10, 0), new TimeOnly(22, 0)));
    }

    [Fact]
    public void Create_TooLongAddress_Throws()
    {
        var address = new string('a', Restaurant.AddressMaxLength + 1);

        Assert.Throws<BusinessRuleException>(() =>
            Restaurant.Create("Name", address, new TimeOnly(10, 0), new TimeOnly(22, 0)));
    }

    [Theory]
    // Overnight 18:00–02:00: the small hours before closing belong to the evening before.
    [InlineData("18:00", "02:00", "2026-12-11T00:00", "2026-12-10")]
    [InlineData("18:00", "02:00", "2026-12-11T01:59", "2026-12-10")]
    [InlineData("18:00", "02:00", "2026-12-11T02:00", "2026-12-11")] // closed: a new day
    [InlineData("18:00", "02:00", "2026-12-11T10:00", "2026-12-11")]
    [InlineData("18:00", "02:00", "2026-12-10T23:59", "2026-12-10")]
    [InlineData("18:00", "02:00", "2027-01-01T00:30", "2026-12-31")]
    // Closing at midnight, daytime hours and around the clock: always the calendar date.
    [InlineData("12:00", "00:00", "2026-12-11T00:00", "2026-12-11")]
    [InlineData("10:00", "22:00", "2026-12-11T01:00", "2026-12-11")]
    [InlineData("10:00", "22:00", "2026-12-11T23:00", "2026-12-11")]
    [InlineData("09:00", "09:00", "2026-12-11T01:00", "2026-12-11")]
    public void OpeningDayOf_AssignsAfterMidnightHoursToTheEveningBefore(
        string open, string close, string moment, string expected)
    {
        var restaurant = Create(open, close);

        var day = restaurant.OpeningDayOf(DateTime.Parse(moment, CultureInfo.InvariantCulture));

        Assert.Equal(DateOnly.Parse(expected, CultureInfo.InvariantCulture), day);
    }

    [Fact]
    public void Update_TrimsTextAndReplacesHours()
    {
        var restaurant = Create("10:00", "22:00");

        restaurant.Update("  Night Owl  ", " Podil 5 ", new TimeOnly(20, 0), new TimeOnly(4, 0));

        Assert.Equal("Night Owl", restaurant.Name);
        Assert.Equal("Podil 5", restaurant.Address);
        Assert.True(restaurant.ClosesAfterMidnight);
    }
}
