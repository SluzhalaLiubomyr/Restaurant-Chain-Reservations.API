namespace Reservations.Domain.Entities;

/// <summary>Lifecycle of a reservation. Created and Confirmed are the active statuses that occupy a table.</summary>
public enum ReservationStatus
{
    Created,
    Confirmed,
    Completed,
    Cancelled,
    NoShow,
}
