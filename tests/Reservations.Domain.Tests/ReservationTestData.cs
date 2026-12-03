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
        TimeSpan? duration = null, int guests = 2, TimeProvider? clock = null) =>
        Reservation.Create(
            customerId: 1, table ?? Table(), restaurant ?? AlwaysOpen(),
            startsAt, duration ?? ReservationRules.DefaultDuration, guests, clock ?? Clock());

    /// <summary>Tomorrow (relative to the fake clock) at the given local time.</summary>
    public static DateTime Tomorrow(int hour, int minute = 0) =>
        ChainTime.Now(Clock()).Date.AddDays(1).AddHours(hour).AddMinutes(minute);
}
