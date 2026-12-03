using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Tests;

public class EmployeeTests
{
    [Fact]
    public void Create_StoresPositionAndRestaurant()
    {
        var employee = Employee.Create("Ivan Petrenko", 2, EmployeePosition.Waiter);

        Assert.Equal("Ivan Petrenko", employee.Name);
        Assert.Equal(2, employee.RestaurantId);
        Assert.Equal(EmployeePosition.Waiter, employee.Position);
    }

    [Fact]
    public void Update_CanMoveToAnotherRestaurantAndChangePosition()
    {
        var employee = Employee.Create("Ivan Petrenko", 2, EmployeePosition.Waiter);

        employee.Update("Ivan Petrenko", 5, EmployeePosition.Manager);

        Assert.Equal(5, employee.RestaurantId);
        Assert.Equal(EmployeePosition.Manager, employee.Position);
    }

    [Fact]
    public void Create_UndefinedPosition_Throws()
    {
        Assert.Throws<BusinessRuleException>(() => Employee.Create("Ivan", 1, (EmployeePosition)42));
    }

    [Fact]
    public void Create_WithoutRestaurant_Throws()
    {
        Assert.Throws<BusinessRuleException>(() => Employee.Create("Ivan", 0, EmployeePosition.Waiter));
    }
}
