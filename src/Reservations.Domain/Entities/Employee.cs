using Reservations.Domain.Common;
using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Entities;

/// <summary>A member of staff who works at one restaurant as a waiter or a manager.</summary>
public class Employee
{
    public const int NameMaxLength = 200;

    public int Id { get; private set; }
    public string Name { get; private set; } = null!;
    public int RestaurantId { get; private set; }
    public EmployeePosition Position { get; private set; }

    private Employee() { } // EF Core

    public static Employee Create(string name, int restaurantId, EmployeePosition position)
    {
        var employee = new Employee();
        employee.Update(name, restaurantId, position);
        return employee;
    }

    public void Update(string name, int restaurantId, EmployeePosition position)
    {
        if (!Enum.IsDefined(position))
            throw new BusinessRuleException($"Position '{position}' is not valid.");

        Name = Guard.Text(name, nameof(Name), NameMaxLength);
        RestaurantId = Guard.Id(restaurantId, nameof(RestaurantId));
        Position = position;
    }
}
