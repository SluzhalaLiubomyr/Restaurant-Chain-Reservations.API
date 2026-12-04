using System.Globalization;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Rules;

/// <summary>
/// Business rules a reservation slot must satisfy. Each Ensure* method throws
/// <see cref="BusinessRuleException"/> (422) with a readable reason.
/// </summary>
public static class ReservationRules
{
    public static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(6);
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromHours(2);

    /// <summary>How far ahead a reservation may start (rule 4).</summary>
    public static readonly TimeSpan MaxBookingHorizon = TimeSpan.FromDays(30);

    /// <summary>Cleaning time a table needs after a visit before the next one may start (rule 3).</summary>
    public static readonly TimeSpan CleaningBuffer = TimeSpan.FromMinutes(15);

    /// <summary>The duration must be between 30 minutes and 6 hours.</summary>
    public static void EnsureValidDuration(TimeSpan duration)
    {
        if (duration < MinDuration || duration > MaxDuration)
            throw new BusinessRuleException(
                $"The duration must be between {MinDuration.TotalMinutes:0} and {MaxDuration.TotalMinutes:0} minutes.");
    }

    /// <summary>Rule 1: the whole reservation must fit inside one opening window of the restaurant.</summary>
    public static void EnsureWithinOpeningHours(Restaurant restaurant, DateTime startsAt, TimeSpan duration)
    {
        if (!restaurant.IsOpenDuring(startsAt, startsAt + duration))
            throw new BusinessRuleException(
                $"The reservation {Format(startsAt)}–{Format(startsAt + duration)} does not fit inside the " +
                $"restaurant's opening hours {restaurant.OpenTime:HH\\:mm}–{restaurant.CloseTime:HH\\:mm}.");
    }

    /// <summary>Rule 2: the guest count must be between 1 and the table's seat count.</summary>
    public static void EnsureGuestsFitTable(int guestCount, Table table)
    {
        if (guestCount < 1)
            throw new BusinessRuleException("The guest count must be at least 1.");
        if (guestCount > table.Seats)
            throw new BusinessRuleException(
                $"Table {table.Number} has {table.Seats} seats and cannot take {guestCount} guests.");
    }

    /// <summary>Rule 4: the start may not be in the past nor more than 30 days ahead of <paramref name="now"/>.</summary>
    public static void EnsureWithinBookingWindow(DateTime startsAt, DateTime now)
    {
        if (startsAt < now)
            throw new BusinessRuleException($"The reservation cannot start in the past (now is {Format(now)}).");
        if (startsAt > now + MaxBookingHorizon)
            throw new BusinessRuleException(
                $"The reservation can start at most {MaxBookingHorizon.TotalDays:0} days ahead (latest {Format(now + MaxBookingHorizon)}).");
    }

    /// <summary>
    /// Rule 3: a candidate slot conflicts with an existing reservation when both are on the same table,
    /// the existing one is active (Created or Confirmed), and each starts before the other's end plus
    /// the 15-minute <see cref="CleaningBuffer"/>. This matches the database exclusion constraint exactly.
    /// </summary>
    public static bool Conflicts(Reservation existing, int tableId, DateTime startsAt, TimeSpan duration) =>
        existing.TableId == tableId
        && existing.IsActive
        && existing.StartsAt < startsAt + duration + CleaningBuffer
        && startsAt < existing.EndsAt + CleaningBuffer;

    /// <summary>Rule 3: the slot may not overlap, or come within 15 minutes of, an active booking of the table.</summary>
    public static void EnsureNoConflict(
        IEnumerable<Reservation> existing, int tableId, DateTime startsAt, TimeSpan duration)
    {
        var conflict = existing
            .Where(r => Conflicts(r, tableId, startsAt, duration))
            .OrderBy(r => r.StartsAt)
            .FirstOrDefault();
        if (conflict is not null)
            throw new BusinessRuleException(
                $"The table is already booked {Format(conflict.StartsAt)}–{Format(conflict.EndsAt)}. " +
                $"Bookings of one table must be at least {CleaningBuffer.TotalMinutes:0} minutes apart.");
    }

    internal static string Format(DateTime value) =>
        value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
