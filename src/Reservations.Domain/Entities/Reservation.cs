using Reservations.Domain.Common;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;

namespace Reservations.Domain.Entities;

/// <summary>
/// A booking of one table for a customer. <see cref="StartsAt"/> is Kyiv local time.
/// <see cref="RestaurantId"/> is copied from the table so filters and reports need no join.
/// </summary>
/// <remarks>
/// Lifecycle (rule 5):
/// Created → Confirmed (before the start),
/// Created | Confirmed → Cancelled (before the start),
/// Created | Confirmed → NoShow (at or after the start),
/// Confirmed → Completed.
/// Completed, Cancelled and NoShow are final.
/// Once an order is open (<see cref="HasOrder"/>), the reservation is settled through the order: it can no longer
/// be edited, cancelled, marked as a no-show or completed by hand; closing the order completes it.
/// </remarks>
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

    /// <summary>
    /// An order has been opened for this reservation and not deleted. Only <see cref="Order"/> sets and clears it,
    /// so the reservation row changes in the same save as the order.
    /// </summary>
    public bool HasOrder { get; private set; }

    public DateTime EndsAt => StartsAt + Duration;

    /// <summary>Created and Confirmed reservations occupy their table; the others don't.</summary>
    public bool IsActive => Status is ReservationStatus.Created or ReservationStatus.Confirmed;

    private Reservation() { } // EF Core

    /// <summary>
    /// Creates a reservation in the <see cref="ReservationStatus.Created"/> status after checking the duration,
    /// rule 1 (opening hours), rule 2 (guests vs. seats), rule 3 (no overlap with the table's active bookings,
    /// 15-minute buffer) and rule 4 (not in the past, at most 30 days ahead).
    /// </summary>
    /// <param name="customerId">The customer making the booking.</param>
    /// <param name="table">The booked table.</param>
    /// <param name="restaurant">The table's restaurant, for its opening hours.</param>
    /// <param name="startsAt">Start time; an unspecified kind is taken as Kyiv local time.</param>
    /// <param name="duration">Length of the visit, 30 min – 6 h.</param>
    /// <param name="guestCount">Number of guests, 1 – the table's seats.</param>
    /// <param name="tableBookings">Existing reservations of the table around the requested slot;
    /// inactive ones and ones on other tables are ignored.</param>
    /// <param name="clock">Source of "now".</param>
    public static Reservation Create(
        int customerId, Table table, Restaurant restaurant,
        DateTime startsAt, TimeSpan duration, int guestCount,
        IEnumerable<Reservation> tableBookings, TimeProvider clock)
    {
        var start = ChainTime.ToLocal(startsAt);
        EnsureSlotIsValid(table, restaurant, start, duration, guestCount, tableBookings, clock);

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

    /// <summary>
    /// Changes the time, duration, table or guest count. Allowed only while the reservation is Created or
    /// Confirmed, has not started and has no order; the new table must belong to the same restaurant. Rules 1–4
    /// are checked again, and the reservation's own current slot is ignored in the overlap check. The status is kept.
    /// </summary>
    /// <param name="table">The new (or same) table.</param>
    /// <param name="restaurant">The reservation's restaurant, for its opening hours.</param>
    /// <param name="startsAt">New start; an unspecified kind is taken as Kyiv local time.</param>
    /// <param name="duration">New length of the visit, 30 min – 6 h.</param>
    /// <param name="guestCount">New number of guests.</param>
    /// <param name="tableBookings">Existing reservations of the new table around the requested slot;
    /// this reservation itself may be among them and is ignored.</param>
    /// <param name="clock">Source of "now".</param>
    public void Update(
        Table table, Restaurant restaurant,
        DateTime startsAt, TimeSpan duration, int guestCount,
        IEnumerable<Reservation> tableBookings, TimeProvider clock)
    {
        EnsureNoOrder("edit");
        if (!IsActive)
            throw new BusinessRuleException(
                $"Only a Created or Confirmed reservation can be edited; this one is {Status}.");
        EnsureNotStarted("edit", ChainTime.Now(clock));
        if (table.RestaurantId != RestaurantId)
            throw new BusinessRuleException(
                "A reservation can only be moved to another table of the same restaurant.");

        var start = ChainTime.ToLocal(startsAt);
        EnsureSlotIsValid(
            table, restaurant, start, duration, guestCount, tableBookings.Where(r => !IsSameAs(r)), clock);

        TableId = table.Id;
        StartsAt = start;
        Duration = duration;
        GuestCount = guestCount;
    }

    /// <summary>Created → Confirmed, only before the start.</summary>
    public void Confirm(TimeProvider clock)
    {
        EnsureStatus("confirm", ReservationStatus.Created);
        EnsureNotStarted("confirm", ChainTime.Now(clock));
        Status = ReservationStatus.Confirmed;
    }

    /// <summary>Created | Confirmed → Cancelled, only before the start and without an order. Frees the table.</summary>
    public void Cancel(TimeProvider clock)
    {
        EnsureNoOrder("cancel");
        EnsureStatus("cancel", ReservationStatus.Created, ReservationStatus.Confirmed);
        EnsureNotStarted("cancel", ChainTime.Now(clock));
        Status = ReservationStatus.Cancelled;
    }

    /// <summary>Created | Confirmed → NoShow, only at or after the start and without an order. Frees the table.</summary>
    public void MarkNoShow(TimeProvider clock)
    {
        EnsureNoOrder("mark as no-show");
        EnsureStatus("mark as no-show", ReservationStatus.Created, ReservationStatus.Confirmed);
        var now = ChainTime.Now(clock);
        if (now < StartsAt)
            throw new BusinessRuleException(
                $"A reservation can be marked as no-show only once it has started ({ReservationRules.Format(StartsAt)}).");
        Status = ReservationStatus.NoShow;
    }

    /// <summary>
    /// Confirmed → Completed by hand, for a visit without an order. A reservation with an order is completed by
    /// closing the order.
    /// </summary>
    public void Complete()
    {
        EnsureNoOrder("complete");
        CompleteVisit();
    }

    /// <summary>Records that an order was opened for this reservation. Called by <see cref="Order.Create"/>.</summary>
    internal void OrderOpened()
    {
        if (HasOrder)
            throw new BusinessRuleException($"Reservation {Id} already has an order.");
        HasOrder = true;
    }

    /// <summary>Records that the reservation's open order was deleted. Called by <see cref="Order.Delete"/>.</summary>
    internal void OrderDeleted() => HasOrder = false;

    /// <summary>Confirmed → Completed when the reservation's order is closed. Called by <see cref="Order.Close"/>.</summary>
    internal void OrderClosed() => CompleteVisit();

    private void CompleteVisit()
    {
        EnsureStatus("complete", ReservationStatus.Confirmed);
        Status = ReservationStatus.Completed;
    }

    private void EnsureNoOrder(string action)
    {
        if (HasOrder)
            throw new BusinessRuleException($"Cannot {action} reservation {Id}: it already has an order.");
    }

    private static void EnsureSlotIsValid(
        Table table, Restaurant restaurant, DateTime start, TimeSpan duration, int guestCount,
        IEnumerable<Reservation> tableBookings, TimeProvider clock)
    {
        ReservationRules.EnsureValidDuration(duration);
        ReservationRules.EnsureGuestsFitTable(guestCount, table);
        ReservationRules.EnsureWithinOpeningHours(restaurant, start, duration);
        ReservationRules.EnsureWithinBookingWindow(start, ChainTime.Now(clock));
        ReservationRules.EnsureNoConflict(tableBookings, table.Id, start, duration);
    }

    private void EnsureStatus(string action, params ReservationStatus[] allowed)
    {
        if (!allowed.Contains(Status))
            throw new BusinessRuleException(
                $"Cannot {action} a reservation that is {Status}; allowed only from {string.Join(" or ", allowed)}.");
    }

    private void EnsureNotStarted(string action, DateTime now)
    {
        if (now >= StartsAt)
            throw new BusinessRuleException(
                $"Cannot {action} a reservation that has already started ({ReservationRules.Format(StartsAt)}).");
    }

    /// <summary>The same reservation: the same instance, or a different instance with the same saved id.</summary>
    private bool IsSameAs(Reservation other) => ReferenceEquals(this, other) || (Id != 0 && other.Id == Id);
}
