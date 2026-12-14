using Microsoft.Extensions.Time.Testing;
using Reservations.Domain.Common;
using Reservations.Domain.Entities;
using Reservations.Domain.Rules;

namespace Reservations.Domain.Tests;

/// <summary>Shared builders for reservation tests. The fake clock is fixed at 2026-06-10 12:00 Kyiv time.</summary>
internal static class ReservationTestData
{
    public static FakeTimeProvider Clock() =>
        new(new DateTimeOffset(2026, 6, 10, 9, 0, 0, TimeSpan.Zero)); // 12:00 in Kyiv (UTC+3 in summer)

    public static Restaurant Restaurant(int openHour, int closeHour) =>
        Entities.Restaurant.Create("Smak", "Khreshchatyk 1", new TimeOnly(openHour, 0), new TimeOnly(closeHour, 0));

    /// <summary>A restaurant that never closes, so only the rule under test can fail.</summary>
    public static Restaurant AlwaysOpen() => Restaurant(0, 0);

    public static Table Table(int seats = 4) => Entities.Table.Create(restaurantId: 1, number: 7, seats);

    public static Reservation Book(
        DateTime startsAt, Restaurant? restaurant = null, Table? table = null,
        TimeSpan? duration = null, int guests = 2, TimeProvider? clock = null,
        IEnumerable<Reservation>? existing = null) =>
        Reservation.Create(
            customerId: 1, table ?? Table(), restaurant ?? AlwaysOpen(),
            startsAt, duration ?? ReservationRules.DefaultDuration, guests, existing ?? [], clock ?? Clock());

    /// <summary>
    /// Forces a status without going through the transitions, so a test can start from any status
    /// regardless of the clock (e.g. a future reservation that is already NoShow).
    /// </summary>
    public static Reservation WithStatus(this Reservation reservation, ReservationStatus status)
    {
        typeof(Reservation).GetProperty(nameof(Reservation.Status))!.SetValue(reservation, status);
        return reservation;
    }

    /// <summary>Forces <see cref="Reservation.HasOrder"/>, e.g. for a Completed visit whose order was closed.</summary>
    public static Reservation WithHasOrder(this Reservation reservation, bool hasOrder = true)
    {
        typeof(Reservation).GetProperty(nameof(Reservation.HasOrder))!.SetValue(reservation, hasOrder);
        return reservation;
    }

    /// <summary>Gives a reservation the id the database would assign.</summary>
    public static Reservation WithId(this Reservation reservation, int id)
    {
        typeof(Reservation).GetProperty(nameof(Reservation.Id))!.SetValue(reservation, id);
        return reservation;
    }

    /// <summary>Gives a table the id the database would assign.</summary>
    public static Table WithId(this Table table, int id)
    {
        typeof(Table).GetProperty(nameof(Entities.Table.Id))!.SetValue(table, id);
        return table;
    }

    /// <summary>Gives an employee the id the database would assign.</summary>
    public static Employee WithId(this Employee employee, int id)
    {
        typeof(Employee).GetProperty(nameof(Employee.Id))!.SetValue(employee, id);
        return employee;
    }

    /// <summary>Gives a menu item the id the database would assign.</summary>
    public static MenuItem WithId(this MenuItem menuItem, int id)
    {
        typeof(MenuItem).GetProperty(nameof(MenuItem.Id))!.SetValue(menuItem, id);
        return menuItem;
    }

    /// <summary>Gives an order line the id the database would assign.</summary>
    public static OrderItem WithId(this OrderItem item, int id)
    {
        typeof(OrderItem).GetProperty(nameof(OrderItem.Id))!.SetValue(item, id);
        return item;
    }

    /// <summary>Tomorrow (relative to the fake clock) at the given local time.</summary>
    public static DateTime Tomorrow(int hour, int minute = 0) =>
        ChainTime.Now(Clock()).Date.AddDays(1).AddHours(hour).AddMinutes(minute);
}
