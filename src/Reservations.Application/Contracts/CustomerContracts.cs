using System.ComponentModel.DataAnnotations;
using Reservations.Domain.Entities;

namespace Reservations.Application.Contracts;

/// <summary>Body for creating or updating a customer.</summary>
/// <param name="Name">Full name.</param>
/// <param name="Phone">Phone in international (E.164) format, e.g. "+380501234567". Unique.</param>
public sealed record CustomerRequest(
    [Required, StringLength(Customer.NameMaxLength, MinimumLength = 1)] string Name,
    [Required, RegularExpression(Customer.PhonePattern, ErrorMessage = "Phone must be in international format, e.g. +380501234567.")]
    string Phone);

/// <summary>A customer as returned by the API.</summary>
/// <param name="Id">Customer id.</param>
/// <param name="Name">Full name.</param>
/// <param name="Phone">Phone in E.164 format.</param>
public sealed record CustomerResponse(int Id, string Name, string Phone)
{
    public static CustomerResponse From(Customer c) => new(c.Id, c.Name, c.Phone);
}

/// <summary>Filter and page for the customer list.</summary>
public sealed class CustomerListQuery : PageQuery
{
    /// <summary>Optional text: matches a name containing it (case-insensitive) or a phone starting with it.</summary>
    [StringLength(Customer.NameMaxLength)]
    public string? Search { get; init; }
}
