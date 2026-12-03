using Reservations.Domain.Exceptions;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>Rule 1: the whole reservation fits inside opening hours.</summary>
public class OpeningHoursRuleTests
{
    private static readonly TimeSpan TwoHours = TimeSpan.FromHours(2);

    [Theory]
    [InlineData(13, 0)]  // well inside 10:00–22:00
    [InlineData(10, 0)]  // starts exactly at opening
    [InlineData(20, 0)]  // ends exactly at closing (22:00)
    public void DayRestaurant_InsideHours_IsAccepted(int hour, int minute)
    {
        var reservation = Book(Tomorrow(hour, minute), Restaurant(10, 22), duration: TwoHours);

        Assert.Equal(Tomorrow(hour, minute), reservation.StartsAt);
    }

    [Theory]
    [InlineData(20, 1)]  // ends 22:01, spills over closing
    [InlineData(21, 0)]  // ends 23:00
    [InlineData(9, 59)]  // starts before opening
    [InlineData(8, 0)]   // entirely before opening
    [InlineData(23, 0)]  // entirely after closing
    public void DayRestaurant_OutsideHours_Throws(int hour, int minute)
    {
        Assert.Throws<BusinessRuleException>(() =>
            Book(Tomorrow(hour, minute), Restaurant(10, 22), duration: TwoHours));
    }

    // Start times are minutes after tomorrow's midnight, so values ≥ 1440 fall on the day after.
    [Theory]
    [InlineData(18 * 60, 120)]        // 18:00–20:00, starts exactly at opening
    [InlineData(22 * 60 + 30, 120)]   // 22:30–00:30, crosses midnight
    [InlineData(24 * 60, 120)]        // 00:00–02:00, ends exactly at closing
    [InlineData(24 * 60 + 30, 90)]    // 00:30–02:00, after midnight in the previous evening's window
    public void OvernightRestaurant_InsideHours_IsAccepted(int startMinute, int durationMinutes)
    {
        var start = Tomorrow(0).AddMinutes(startMinute);

        var reservation = Book(start, Restaurant(18, 2), duration: TimeSpan.FromMinutes(durationMinutes));

        Assert.Equal(start, reservation.StartsAt);
    }

    [Theory]
    [InlineData(23 * 60 + 30, 180)]   // 23:30–02:30, spills over closing
    [InlineData(25 * 60, 120)]        // 01:00–03:00, spills over closing
    [InlineData(17 * 60, 120)]        // 17:00, starts before opening
    [InlineData(26 * 60, 60)]         // 02:00, after closing
    [InlineData(12 * 60, 60)]         // midday, closed
    public void OvernightRestaurant_OutsideHours_Throws(int startMinute, int durationMinutes)
    {
        var start = Tomorrow(0).AddMinutes(startMinute);

        Assert.Throws<BusinessRuleException>(() =>
            Book(start, Restaurant(18, 2), duration: TimeSpan.FromMinutes(durationMinutes)));
    }

    [Fact]
    public void AroundTheClockRestaurant_AcceptsAnyTime()
    {
        var start = Tomorrow(23, 30);

        var reservation = Book(start, Restaurant(9, 9), duration: TimeSpan.FromHours(6));

        Assert.Equal(start, reservation.StartsAt);
    }
}
