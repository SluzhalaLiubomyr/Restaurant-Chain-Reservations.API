using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Tests;

public class TableTests
{
    [Fact]
    public void Create_ValidValues_StoresThem()
    {
        var table = Table.Create(restaurantId: 3, number: 12, seats: 4);

        Assert.Equal(3, table.RestaurantId);
        Assert.Equal(12, table.Number);
        Assert.Equal(4, table.Seats);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(-1, 4)]
    [InlineData(1, 0)]
    [InlineData(1, Table.MaxSeats + 1)]
    public void Create_OutOfRangeNumberOrSeats_Throws(int number, int seats)
    {
        Assert.Throws<BusinessRuleException>(() => Table.Create(1, number, seats));
    }

    [Fact]
    public void Create_WithoutRestaurant_Throws()
    {
        Assert.Throws<BusinessRuleException>(() => Table.Create(0, 1, 4));
    }

    [Fact]
    public void Update_ChangesSeatCountAndKeepsRestaurant()
    {
        var table = Table.Create(3, 12, 4);

        table.Update(12, 6);

        Assert.Equal(6, table.Seats);
        Assert.Equal(3, table.RestaurantId);
    }
}
