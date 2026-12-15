using System.ComponentModel.DataAnnotations;
using Reservations.Domain.Entities;

namespace Reservations.Application.Contracts;

/// <summary>Body for creating a reservation.</summary>
/// <param name="CustomerId">The customer making the booking.</param>
/// <param name="TableId">The table to book; the restaurant is taken from it.</param>
/// <param name="StartsAt">Start time in Europe/Kyiv local time, e.g. <c>2026-12-05T19:00:00</c>.
/// A value with a UTC offset is converted to Kyiv time.</param>
/// <param name="DurationMinutes">Length of the visit in minutes, 30–360. Defaults to 120.</param>
/// <param name="GuestCount">Number of guests, from 1 up to the table's seats.</param>
public sealed record CreateReservationRequest(
    [Required, Range(1, int.MaxValue)] int? CustomerId,
    [Required, Range(1, int.MaxValue)] int? TableId,
    [Required] DateTime? StartsAt,
    [Range(30, 360)] int? DurationMinutes,
    [Required] int? GuestCount);

/// <summary>Body for editing a reservation. Every field is required: the values replace the current ones.</summary>
/// <param name="TableId">The table; it must belong to the reservation's restaurant.</param>
/// <param name="StartsAt">Start time in Europe/Kyiv local time, e.g. <c>2026-12-05T19:00:00</c>.
/// A value with a UTC offset is converted to Kyiv time.</param>
/// <param name="DurationMinutes">Length of the visit in minutes, 30–360.</param>
/// <param name="GuestCount">Number of guests, from 1 up to the table's seats.</param>
public sealed record UpdateReservationRequest(
    [Required, Range(1, int.MaxValue)] int? TableId,
    [Required] DateTime? StartsAt,
    [Required, Range(30, 360)] int? DurationMinutes,
    [Required] int? GuestCount);

/// <summary>A reservation as returned by the API.</summary>
/// <param name="Id">Reservation id.</param>
/// <param name="CustomerId">The customer.</param>
/// <param name="CustomerName">The customer's name.</param>
/// <param name="TableId">The booked table.</param>
/// <param name="TableNumber">The table's number within its restaurant.</param>
/// <param name="RestaurantId">The table's restaurant.</param>
/// <param name="StartsAt">Start, Europe/Kyiv local time.</param>
/// <param name="EndsAt">End, Europe/Kyiv local time.</param>
/// <param name="DurationMinutes">Length of the visit in minutes.</param>
/// <param name="GuestCount">Number of guests.</param>
/// <param name="Status">Created, Confirmed, Completed, Cancelled or NoShow.</param>
/// <param name="OrderId">The reservation's order, or <c>null</c> while none has been opened.</param>
public sealed record ReservationResponse(
    int Id, int CustomerId, string CustomerName, int TableId, int TableNumber, int RestaurantId,
    DateTime StartsAt, DateTime EndsAt, int DurationMinutes, int GuestCount, ReservationStatus Status,
    int? OrderId)
{
    public static ReservationResponse From(Reservation r, string customerName, int tableNumber, int? orderId) => new(
        r.Id, r.CustomerId, customerName, r.TableId, tableNumber, r.RestaurantId,
        r.StartsAt, r.EndsAt, (int)r.Duration.TotalMinutes, r.GuestCount, r.Status, orderId);
}

/// <summary>Filters and page for the reservation list. Every filter is optional and they combine with AND.</summary>
public sealed class ReservationListQuery : PageQuery
{
    /// <summary>Only reservations of this restaurant.</summary>
    [Range(1, int.MaxValue)]
    public int? RestaurantId { get; init; }

    /// <summary>Only reservations starting on this day (Europe/Kyiv local time), e.g. <c>2026-12-05</c>.</summary>
    public DateOnly? Date { get; init; }

    /// <summary>Only reservations in this status: Created, Confirmed, Completed, Cancelled or NoShow.</summary>
    [EnumDataType(typeof(ReservationStatus))]
    public ReservationStatus? Status { get; init; }
}

/// <summary>One row of the reservation list.</summary>
/// <param name="Id">Reservation id.</param>
/// <param name="RestaurantId">The restaurant.</param>
/// <param name="CustomerId">The customer.</param>
/// <param name="CustomerName">The customer's name.</param>
/// <param name="TableId">The booked table.</param>
/// <param name="TableNumber">The table's number within its restaurant.</param>
/// <param name="StartsAt">Start, Europe/Kyiv local time.</param>
/// <param name="EndsAt">End, Europe/Kyiv local time.</param>
/// <param name="DurationMinutes">Length of the visit in minutes.</param>
/// <param name="GuestCount">Number of guests.</param>
/// <param name="Status">Created, Confirmed, Completed, Cancelled or NoShow.</param>
/// <param name="OrderId">The reservation's order, or <c>null</c> while none has been opened.</param>
public sealed record ReservationListItem(
    int Id, int RestaurantId, int CustomerId, string CustomerName, int TableId, int TableNumber,
    DateTime StartsAt, DateTime EndsAt, int DurationMinutes, int GuestCount, ReservationStatus Status,
    int? OrderId);
