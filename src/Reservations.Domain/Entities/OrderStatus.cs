namespace Reservations.Domain.Entities;

/// <summary>Lifecycle of an order. A Closed order can no longer change.</summary>
public enum OrderStatus
{
    Open,
    Closed,
}
