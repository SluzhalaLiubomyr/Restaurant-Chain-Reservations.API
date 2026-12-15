using System.ComponentModel.DataAnnotations;
using Reservations.Domain.Entities;

namespace Reservations.Application.Contracts;

/// <summary>Body for creating or updating an employee.</summary>
/// <param name="Name">Full name.</param>
/// <param name="RestaurantId">Restaurant the employee works at.</param>
/// <param name="Position">Waiter or Manager. Only waiters can serve orders.</param>
public sealed record EmployeeRequest(
    [Required, StringLength(Employee.NameMaxLength, MinimumLength = 1)] string Name,
    [Required, Range(1, int.MaxValue)] int? RestaurantId,
    [Required] EmployeePosition? Position);

/// <summary>An employee as returned by the API.</summary>
/// <param name="Id">Employee id.</param>
/// <param name="Name">Full name.</param>
/// <param name="RestaurantId">Restaurant the employee works at.</param>
/// <param name="Position">Waiter or Manager.</param>
public sealed record EmployeeResponse(int Id, string Name, int RestaurantId, EmployeePosition Position)
{
    public static EmployeeResponse From(Employee e) => new(e.Id, e.Name, e.RestaurantId, e.Position);
}
