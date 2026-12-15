using System.ComponentModel.DataAnnotations;
using Reservations.Domain.Entities;

namespace Reservations.Application.Contracts;

/// <summary>Body for creating or updating a table.</summary>
/// <param name="Number">Table number, unique within the restaurant.</param>
/// <param name="Seats">Number of seats; a reservation's guest count cannot exceed it.</param>
public sealed record TableRequest(
    [Required, Range(1, Table.MaxNumber)] int? Number,
    [Required, Range(1, Table.MaxSeats)] int? Seats);

/// <summary>A table as returned by the API.</summary>
/// <param name="Id">Table id.</param>
/// <param name="RestaurantId">Restaurant the table belongs to.</param>
/// <param name="Number">Table number within the restaurant.</param>
/// <param name="Seats">Number of seats.</param>
public sealed record TableResponse(int Id, int RestaurantId, int Number, int Seats)
{
    public static TableResponse From(Table t) => new(t.Id, t.RestaurantId, t.Number, t.Seats);
}
