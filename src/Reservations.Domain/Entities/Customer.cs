using System.Text.RegularExpressions;
using Reservations.Domain.Common;
using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Entities;

/// <summary>
/// A guest of the chain. <see cref="Phone"/> identifies the customer and is unique
/// (enforced by a database index). It is stored in E.164 form, e.g. "+380501234567".
/// </summary>
public partial class Customer
{
    public const int NameMaxLength = 200;
    public const int PhoneMaxLength = 16;

    /// <summary>E.164: a plus sign followed by 7–15 digits, the first of which is not zero.</summary>
    public const string PhonePattern = @"^\+[1-9][0-9]{6,14}$";

    public int Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string Phone { get; private set; } = null!;

    private Customer() { } // EF Core

    public static Customer Create(string name, string phone)
    {
        var customer = new Customer();
        customer.Update(name, phone);
        return customer;
    }

    public void Update(string name, string phone)
    {
        Name = Guard.Text(name, nameof(Name), NameMaxLength);
        Phone = NormalizePhone(phone);
    }

    /// <summary>Trims the phone and checks it is in E.164 form.</summary>
    public static string NormalizePhone(string? phone)
    {
        var value = Guard.Text(phone, nameof(Phone), PhoneMaxLength);
        if (!PhoneRegex().IsMatch(value))
            throw new BusinessRuleException("Phone must be in international format, e.g. +380501234567.");
        return value;
    }

    [GeneratedRegex(PhonePattern)]
    private static partial Regex PhoneRegex();
}
