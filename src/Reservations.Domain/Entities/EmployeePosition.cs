namespace Reservations.Domain.Entities;

/// <summary>The role of an employee. Only waiters can serve orders.</summary>
public enum EmployeePosition
{
    Waiter,
    Manager,
}
