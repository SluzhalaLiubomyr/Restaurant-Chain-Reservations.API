using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Tests;

public class MenuItemTests
{
    [Fact]
    public void Create_IsAvailableByDefault_AndPriceHasTwoDecimals()
    {
        var item = MenuItem.Create(1, "Borscht", "Soups", 120.5m);

        Assert.True(item.IsAvailable);
        Assert.Equal(120.50m, item.Price);
        Assert.Equal("120.50", item.Price.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10.005")]
    [InlineData("10000000000.00")]
    public void Create_InvalidPrice_Throws(string price)
    {
        var value = decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Throws<BusinessRuleException>(() => MenuItem.Create(1, "Borscht", "Soups", value));
    }

    [Fact]
    public void SetAvailability_TogglesFlag()
    {
        var item = MenuItem.Create(1, "Borscht", "Soups", 120m);

        item.SetAvailability(false);
        Assert.False(item.IsAvailable);

        item.SetAvailability(true);
        Assert.True(item.IsAvailable);
    }

    [Fact]
    public void Update_ReplacesAllFields()
    {
        var item = MenuItem.Create(1, "Borscht", "Soups", 120m);

        item.Update("Green borscht", "Seasonal", 135.75m, isAvailable: false);

        Assert.Equal("Green borscht", item.Name);
        Assert.Equal("Seasonal", item.Category);
        Assert.Equal(135.75m, item.Price);
        Assert.False(item.IsAvailable);
        Assert.Equal(1, item.RestaurantId);
    }
}
