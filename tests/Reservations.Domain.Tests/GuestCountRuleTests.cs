using Reservations.Domain.Exceptions;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>Rule 2: 1 ≤ guests ≤ the table's seats.</summary>
public class GuestCountRuleTests
{
    [Fact]
    public void GuestsEqualToSeats_IsAccepted()
    {
        var reservation = Book(Tomorrow(12), table: Table(seats: 4), guests: 4);

        Assert.Equal(4, reservation.GuestCount);
    }

    [Fact]
    public void OneGuest_IsAccepted()
    {
        Assert.Equal(1, Book(Tomorrow(12), table: Table(seats: 4), guests: 1).GuestCount);
    }

    [Fact]
    public void SeatsPlusOne_Throws()
    {
        var ex = Assert.Throws<BusinessRuleException>(() => Book(Tomorrow(12), table: Table(seats: 4), guests: 5));

        Assert.Contains("4 seats", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ZeroOrNegativeGuests_Throws(int guests)
    {
        Assert.Throws<BusinessRuleException>(() => Book(Tomorrow(12), table: Table(seats: 4), guests: guests));
    }
}
