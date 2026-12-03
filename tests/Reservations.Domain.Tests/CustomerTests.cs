using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Tests;

public class CustomerTests
{
    [Fact]
    public void Create_TrimsNameAndPhone()
    {
        var customer = Customer.Create("  Olena Koval ", " +380501234567 ");

        Assert.Equal("Olena Koval", customer.Name);
        Assert.Equal("+380501234567", customer.Phone);
    }

    [Theory]
    [InlineData("0501234567")]       // no country code
    [InlineData("+380 50 123 4567")] // spaces
    [InlineData("+0501234567")]      // leading zero after +
    [InlineData("+12345")]           // too short
    [InlineData("+1234567890123456")] // too long
    [InlineData("")]
    public void Create_InvalidPhone_Throws(string phone)
    {
        Assert.Throws<BusinessRuleException>(() => Customer.Create("Olena", phone));
    }

    [Fact]
    public void Create_BlankName_Throws()
    {
        Assert.Throws<BusinessRuleException>(() => Customer.Create(" ", "+380501234567"));
    }
}
