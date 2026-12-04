using Reservations.Domain.Common;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>The availability search applies the same rules as booking.</summary>
public class AvailabilitySearchTests
{
    private static readonly TimeSpan TwoHours = TimeSpan.FromHours(2);

    // Tables 1 (2 seats), 2 (4 seats) and 3 (6 seats).
    private static readonly Table Small = Entities.Table.Create(1, number: 1, seats: 2).WithId(1);
    private static readonly Table Medium = Entities.Table.Create(1, number: 2, seats: 4).WithId(2);
    private static readonly Table Large = Entities.Table.Create(1, number: 3, seats: 6).WithId(3);
    private static readonly Table[] AllTables = [Large, Small, Medium];

    private static IReadOnlyList<Table> Search(
        DateTime startsAt, int guests = 2, Restaurant? restaurant = null,
        IEnumerable<Reservation>? bookings = null, TimeSpan? duration = null) =>
        ReservationRules.FindAvailableTables(
            restaurant ?? AlwaysOpen(), AllTables, bookings ?? [],
            startsAt, duration ?? TwoHours, guests, Clock());

    private static int[] Numbers(IEnumerable<Table> tables) => tables.Select(t => t.Number).ToArray();

    [Fact]
    public void NoBookings_ReturnsEveryTable_OrderedByNumber()
    {
        Assert.Equal([1, 2, 3], Numbers(Search(Tomorrow(12))));
    }

    [Theory]
    [InlineData(1, new[] { 1, 2, 3 })]
    [InlineData(2, new[] { 1, 2, 3 })]
    [InlineData(3, new[] { 2, 3 })]
    [InlineData(4, new[] { 2, 3 })]
    [InlineData(6, new[] { 3 })]
    [InlineData(7, new int[0])]
    public void OnlyTablesWithEnoughSeats_AreReturned(int guests, int[] expected)
    {
        Assert.Equal(expected, Numbers(Search(Tomorrow(12), guests)));
    }

    [Theory]
    [InlineData(9, 0)]    // before opening
    [InlineData(21, 30)]  // spills over closing
    public void SlotOutsideOpeningHours_ReturnsEmpty(int hour, int minute)
    {
        Assert.Empty(Search(Tomorrow(hour, minute), restaurant: Restaurant(10, 22)));
    }

    [Fact]
    public void SlotEndingExactlyAtClose_ReturnsTables()
    {
        Assert.Equal(3, Search(Tomorrow(20), restaurant: Restaurant(10, 22)).Count);
    }

    [Theory]
    [InlineData(23, 0, 3)]   // inside 18:00–02:00
    [InlineData(1, 0, 3)]    // 01:00–02:00 next day, still inside the previous evening's window
    [InlineData(1, 30, 0)]   // 01:30–03:30 spills over 02:00
    [InlineData(17, 0, 0)]   // before opening
    public void OvernightRestaurant(int hour, int minute, int expectedCount)
    {
        var start = hour < 12 ? Tomorrow(hour, minute).AddDays(1) : Tomorrow(hour, minute);
        var duration = hour == 1 && minute == 0 ? TimeSpan.FromHours(1) : TwoHours;

        Assert.Equal(expectedCount, Search(start, restaurant: Restaurant(18, 2), duration: duration).Count);
    }

    [Fact]
    public void SlotInThePast_ReturnsEmpty()
    {
        Assert.Empty(Search(ChainTime.Now(Clock()).AddMinutes(-1)));
    }

    [Fact]
    public void SlotMoreThanThirtyDaysAhead_ReturnsEmpty()
    {
        Assert.Empty(Search(ChainTime.Now(Clock()).AddDays(30).AddMinutes(1)));
        Assert.Equal(3, Search(ChainTime.Now(Clock()).AddDays(30)).Count);
    }

    [Fact]
    public void TableWithBookingWithinFifteenMinutes_IsLeftOut()
    {
        var booking = Book(Tomorrow(12), table: Medium); // 12:00–14:00, blocks until 14:15

        Assert.Equal([1, 3], Numbers(Search(Tomorrow(14, 14), bookings: [booking])));
        Assert.Equal([1, 2, 3], Numbers(Search(Tomorrow(14, 15), bookings: [booking])));
        Assert.Equal([1, 3], Numbers(Search(Tomorrow(9, 46), bookings: [booking])));
        Assert.Equal([1, 2, 3], Numbers(Search(Tomorrow(9, 45), bookings: [booking])));
    }

    [Theory]
    [InlineData(ReservationStatus.Cancelled)]
    [InlineData(ReservationStatus.NoShow)]
    [InlineData(ReservationStatus.Completed)]
    public void TableWithInactiveBooking_IsIncluded(ReservationStatus status)
    {
        var booking = Book(Tomorrow(12), table: Medium).WithStatus(status);

        Assert.Equal([1, 2, 3], Numbers(Search(Tomorrow(12), bookings: [booking])));
    }

    [Fact]
    public void ConfirmedBooking_Blocks()
    {
        var booking = Book(Tomorrow(12), table: Large).WithStatus(ReservationStatus.Confirmed);

        Assert.Equal([1, 2], Numbers(Search(Tomorrow(13), bookings: [booking])));
    }

    [Fact]
    public void InvalidInput_Throws()
    {
        Assert.Throws<BusinessRuleException>(() => Search(Tomorrow(12), guests: 0));
        Assert.Throws<BusinessRuleException>(() => Search(Tomorrow(12), duration: TimeSpan.FromMinutes(29)));
        Assert.Throws<BusinessRuleException>(() => Search(Tomorrow(12), duration: TimeSpan.FromMinutes(361)));
    }

    [Theory]
    [InlineData(10, 0, 2)]
    [InlineData(13, 0, 2)]
    [InlineData(14, 10, 4)]
    [InlineData(16, 0, 5)]
    [InlineData(20, 0, 1)]
    public void EveryReturnedTable_CanActuallyBeBooked(int hour, int minute, int guests)
    {
        var restaurant = Restaurant(10, 22);
        Reservation[] bookings =
        [
            Book(Tomorrow(12), table: Small, restaurant: restaurant),
            Book(Tomorrow(12), table: Medium, restaurant: restaurant, guests: 4),
            Book(Tomorrow(16), table: Large, restaurant: restaurant).WithStatus(ReservationStatus.Cancelled),
        ];
        var start = Tomorrow(hour, minute);

        var found = Search(start, guests, restaurant, bookings);

        Assert.NotEmpty(found);
        foreach (var table in found)
            Book(start, restaurant, table, TwoHours, guests, existing: bookings); // must not throw
        foreach (var table in AllTables.Except(found))
            Assert.Throws<BusinessRuleException>(() =>
                Book(start, restaurant, table, TwoHours, guests, existing: bookings));
    }
}
