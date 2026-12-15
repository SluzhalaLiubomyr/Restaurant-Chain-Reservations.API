using System.ComponentModel.DataAnnotations;

namespace Reservations.Application.Contracts;

/// <summary>Query string of the availability search.</summary>
public sealed class AvailableTablesQuery
{
    /// <summary>Day of the visit, e.g. <c>2026-12-05</c>.</summary>
    [Required]
    public DateOnly? Date { get; init; }

    /// <summary>Start time, Europe/Kyiv local time, e.g. <c>19:00</c>. A time after midnight
    /// (e.g. <c>01:00</c>) on <c>Date</c> falls in the previous evening's window of an overnight restaurant.</summary>
    [Required]
    public TimeOnly? Time { get; init; }

    /// <summary>Length of the visit in minutes, 30–360. Defaults to 120.</summary>
    [Range(30, 360)]
    public int? Duration { get; init; }

    /// <summary>Number of guests, at least 1.</summary>
    [Required, Range(1, int.MaxValue)]
    public int? Guests { get; init; }

    /// <summary>Optional. A reservation to leave out, e.g. the one being edited, so that its own current slot
    /// does not hide its table.</summary>
    [Range(1, int.MaxValue)]
    public int? ExcludeReservationId { get; init; }
}
