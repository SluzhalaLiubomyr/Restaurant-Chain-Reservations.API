using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>
/// Editing a reservation: only while Created or Confirmed and before the start, within the same restaurant,
/// with rules 1–4 checked again and the reservation's own current slot ignored.
/// </summary>
public class ReservationUpdateTests
{
    private static readonly TimeSpan TwoHours = TimeSpan.FromHours(2);

    [Fact]
    public void ShiftWithinOwnSlot_Succeeds()
    {
        var table = Table();
        var reservation = Book(Tomorrow(12), table: table); // 12:00–14:00

        reservation.Update(table, AlwaysOpen(), Tomorrow(12, 30), TwoHours, 3, [reservation], Clock());

        Assert.Equal(Tomorrow(12, 30), reservation.StartsAt);
        Assert.Equal(3, reservation.GuestCount);
    }

    [Fact]
    public void OwnSlotLoadedAsAnotherInstance_IsIgnoredBySavedId()
    {
        var table = Table();
        var reservation = Book(Tomorrow(12), table: table).WithId(5);
        var sameRowLoadedAgain = Book(Tomorrow(12), table: table).WithId(5);

        reservation.Update(table, AlwaysOpen(), Tomorrow(12, 30), TwoHours, 2, [sameRowLoadedAgain], Clock());

        Assert.Equal(Tomorrow(12, 30), reservation.StartsAt);
    }

    [Fact]
    public void IntoAnotherBookingsBuffer_IsRefused()
    {
        var table = Table();
        var other = Book(Tomorrow(12), table: table);          // 12:00–14:00, blocks until 14:15
        var reservation = Book(Tomorrow(17), table: table);

        var ex = Assert.Throws<BusinessRuleException>(() =>
            reservation.Update(table, AlwaysOpen(), Tomorrow(14, 10), TwoHours, 2, [other, reservation], Clock()));

        Assert.Contains("15 minutes", ex.Message);
        Assert.Equal(Tomorrow(17), reservation.StartsAt);
    }

    [Fact]
    public void JustOutsideAnotherBookingsBuffer_Succeeds()
    {
        var table = Table();
        var other = Book(Tomorrow(12), table: table);
        var reservation = Book(Tomorrow(17), table: table);

        reservation.Update(table, AlwaysOpen(), Tomorrow(14, 15), TwoHours, 2, [other, reservation], Clock());

        Assert.Equal(Tomorrow(14, 15), reservation.StartsAt);
    }

    [Fact]
    public void MoveToAnotherTableOfTheSameRestaurant_Succeeds()
    {
        var reservation = Book(Tomorrow(12), table: Table().WithId(1));
        var bigTable = Entities.Table.Create(restaurantId: 1, number: 8, seats: 10).WithId(2);

        reservation.Update(bigTable, AlwaysOpen(), Tomorrow(12), TwoHours, 8, [], Clock());

        Assert.Equal(2, reservation.TableId);
        Assert.Equal(8, reservation.GuestCount);
    }

    [Fact]
    public void MoveToATableOfAnotherRestaurant_IsRefused()
    {
        var reservation = Book(Tomorrow(12));
        var foreignTable = Entities.Table.Create(restaurantId: 2, number: 7, seats: 4);

        Assert.Throws<BusinessRuleException>(() =>
            reservation.Update(foreignTable, AlwaysOpen(), Tomorrow(12), TwoHours, 2, [], Clock()));
    }

    [Fact]
    public void ConfirmedReservation_CanBeEditedAndStaysConfirmed()
    {
        var table = Table();
        var reservation = Book(Tomorrow(12), table: table);
        reservation.Confirm(Clock());

        reservation.Update(table, AlwaysOpen(), Tomorrow(13), TwoHours, 2, [reservation], Clock());

        Assert.Equal(ReservationStatus.Confirmed, reservation.Status);
    }

    [Theory]
    [InlineData(ReservationStatus.Completed)]
    [InlineData(ReservationStatus.Cancelled)]
    [InlineData(ReservationStatus.NoShow)]
    public void InactiveReservation_CannotBeEdited(ReservationStatus status)
    {
        var table = Table();
        var reservation = Book(Tomorrow(12), table: table).WithStatus(status);

        var ex = Assert.Throws<BusinessRuleException>(() =>
            reservation.Update(table, AlwaysOpen(), Tomorrow(13), TwoHours, 2, [], Clock()));

        Assert.Contains(status.ToString(), ex.Message);
    }

    [Fact]
    public void StartedReservation_CannotBeEdited()
    {
        var table = Table();
        var clock = Clock();
        var reservation = Book(Tomorrow(12), table: table, clock: clock);
        clock.Advance(TimeSpan.FromDays(1)); // exactly at the start

        var ex = Assert.Throws<BusinessRuleException>(() =>
            reservation.Update(table, AlwaysOpen(), Tomorrow(13), TwoHours, 2, [], clock));

        Assert.Contains("already started", ex.Message);
    }

    [Fact]
    public void TooManyGuestsForTheTable_IsRefused()
    {
        var table = Table(seats: 4);
        var reservation = Book(Tomorrow(12), table: table);

        Assert.Throws<BusinessRuleException>(() =>
            reservation.Update(table, AlwaysOpen(), Tomorrow(12), TwoHours, 5, [], Clock()));
        Assert.Equal(2, reservation.GuestCount);
    }

    [Fact]
    public void MovingOutsideOpeningHours_IsRefused()
    {
        var restaurant = Restaurant(10, 22);
        var table = Table();
        var reservation = Book(Tomorrow(12), restaurant: restaurant, table: table);

        Assert.Throws<BusinessRuleException>(() =>
            reservation.Update(table, restaurant, Tomorrow(21), TwoHours, 2, [], Clock()));
    }

    [Fact]
    public void MovingIntoThePast_IsRefused()
    {
        var table = Table();
        var reservation = Book(Tomorrow(12), table: table);

        Assert.Throws<BusinessRuleException>(() =>
            reservation.Update(table, AlwaysOpen(), Tomorrow(12).AddDays(-2), TwoHours, 2, [], Clock()));
    }

    [Fact]
    public void InvalidDuration_IsRefused()
    {
        var table = Table();
        var reservation = Book(Tomorrow(12), table: table);

        Assert.Throws<BusinessRuleException>(() =>
            reservation.Update(table, AlwaysOpen(), Tomorrow(12), TimeSpan.FromMinutes(20), 2, [], Clock()));
    }
}
