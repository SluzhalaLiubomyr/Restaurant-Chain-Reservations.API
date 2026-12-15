using System.ComponentModel.DataAnnotations;
using Reservations.Domain.Entities;

namespace Reservations.Application.Contracts;

/// <summary>Body for creating or updating a restaurant.</summary>
/// <param name="Name">Display name of the restaurant.</param>
/// <param name="Address">Street address.</param>
/// <param name="OpenTime">Daily opening time, local Europe/Kyiv time, e.g. "18:00".</param>
/// <param name="CloseTime">
/// Daily closing time, e.g. "02:00". A value at or before <paramref name="OpenTime"/>
/// means the restaurant closes after midnight.
/// </param>
public sealed record RestaurantRequest(
    [Required, StringLength(Restaurant.NameMaxLength, MinimumLength = 1)] string Name,
    [Required, StringLength(Restaurant.AddressMaxLength, MinimumLength = 1)] string Address,
    [Required] TimeOnly? OpenTime,
    [Required] TimeOnly? CloseTime);

/// <summary>A restaurant as returned by the API.</summary>
/// <param name="Id">Restaurant id.</param>
/// <param name="Name">Display name.</param>
/// <param name="Address">Street address.</param>
/// <param name="OpenTime">Daily opening time.</param>
/// <param name="CloseTime">Daily closing time.</param>
/// <param name="ClosesAfterMidnight">True when the closing time falls on the next day.</param>
public sealed record RestaurantResponse(
    int Id,
    string Name,
    string Address,
    TimeOnly OpenTime,
    TimeOnly CloseTime,
    bool ClosesAfterMidnight)
{
    public static RestaurantResponse From(Restaurant r) =>
        new(r.Id, r.Name, r.Address, r.OpenTime, r.CloseTime, r.ClosesAfterMidnight);
}
