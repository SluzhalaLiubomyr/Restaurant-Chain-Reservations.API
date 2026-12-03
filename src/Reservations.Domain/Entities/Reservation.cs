using Reservations.Domain.Common;
using Reservations.Domain.Rules;

namespace Reservations.Domain.Entities;

/// <summary>
/// A booking of one table for a customer. <see cref="StartsAt"/> is Kyiv local time.
/// <see cref="RestaurantId"/> is copied from the table so filters and reports need no join.
/// </summary>
public class Reservation
{
    public int Id { get; private set; }
    public int CustomerId { get; private set; }
    public int TableId { get; private set; }
    public int RestaurantId { get; private set; }
    public DateTime StartsAt { get; private set; }
    public TimeSpan Duration { get; private set; }
    public int GuestCount { get; private set; }
    public ReservationStatus Status { get; private set; }

    public DateTime EndsAt => StartsAt + Duration;

    private Reservation() { } // EF Core

    /// <summary>
    /// Creates a reservation in the <see cref="ReservationStatus.Created"/> status after checking the duration,
    /// rule 1 (opening hours), rule 2 (guests vs. seats) and rule 4 (not in the past, at most 30 days ahead).
    /// </summary>
    /// <param name="customerId">The customer making the booking.</param>
    /// <param name="table">The booked table.</param>
    /// <param name="restaurant">The table's restaurant, for its opening hours.</param>
    /// <param name="startsAt">Start time; an unspecified kind is taken as Kyiv local time.</param>
    /// <param name="duration">Length of the visit, 30 min – 6 h.</param>
    /// <param name="guestCount">Number of guests, 1 – the table's seats.</param>
    /// <param name="clock">Source of "now".</param>
    public static Reservation Create(
        int customerId, Table table, Restaurant restaurant,
        DateTime startsAt, TimeSpan duration, int guestCount, TimeProvider clock)
    {
        var start = ChainTime.ToLocal(startsAt);

        ReservationRules.EnsureValidDuration(duration);
        ReservationRules.EnsureGuestsFitTable(guestCount, table);
        ReservationRules.EnsureWithinOpeningHours(restaurant, start, duration);
        ReservationRules.EnsureWithinBookingWindow(start, ChainTime.Now(clock));

        return new Reservation
        {
            CustomerId = Guard.Id(customerId, nameof(CustomerId)),
            TableId = table.Id,
            RestaurantId = table.RestaurantId,
            StartsAt = start,
            Duration = duration,
            GuestCount = guestCount,
            Status = ReservationStatus.Created,
        };
    }
}
