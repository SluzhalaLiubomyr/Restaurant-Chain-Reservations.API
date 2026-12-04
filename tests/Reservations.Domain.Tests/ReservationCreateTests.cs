using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

public class ReservationCreateTests
{
    [Fact]
    public void Create_Valid_HasCreatedStatusAndCopiesRestaurantFromTable()
    {
        var start = Tomorrow(19);

        var reservation = Book(start, guests: 3);

        Assert.Equal(ReservationStatus.Created, reservation.Status);
        Assert.Equal(1, reservation.CustomerId);
        Assert.Equal(1, reservation.RestaurantId);
        Assert.Equal(start, reservation.StartsAt);
        Assert.Equal(TimeSpan.FromHours(2), reservation.Duration);
        Assert.Equal(start.AddHours(2), reservation.EndsAt);
        Assert.Equal(3, reservation.GuestCount);
    }

    [Fact]
    public void Create_UtcStart_IsStoredAsKyivLocalTime()
    {
        var utc = new DateTime(2026, 6, 11, 16, 0, 0, DateTimeKind.Utc);

        var reservation = Book(utc);

        Assert.Equal(new DateTime(2026, 6, 11, 19, 0, 0), reservation.StartsAt);
        Assert.Equal(DateTimeKind.Unspecified, reservation.StartsAt.Kind);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(360)]
    public void Create_DurationAtLimits_IsAccepted(int minutes)
    {
        var reservation = Book(Tomorrow(12), duration: TimeSpan.FromMinutes(minutes));

        Assert.Equal(TimeSpan.FromMinutes(minutes), reservation.Duration);
    }

    [Theory]
    [InlineData(29)]
    [InlineData(361)]
    [InlineData(0)]
    public void Create_DurationOutsideLimits_Throws(int minutes)
    {
        Assert.Throws<BusinessRuleException>(() => Book(Tomorrow(12), duration: TimeSpan.FromMinutes(minutes)));
    }

    [Fact]
    public void Create_WithoutCustomer_Throws()
    {
        Assert.Throws<BusinessRuleException>(() =>
            Reservation.Create(0, Table(), AlwaysOpen(), Tomorrow(12), TimeSpan.FromHours(2), 2, [], Clock()));
    }
}
