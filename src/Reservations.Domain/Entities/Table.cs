using Reservations.Domain.Common;

namespace Reservations.Domain.Entities;

/// <summary>
/// A table in a restaurant. <see cref="Number"/> is unique within the restaurant
/// (enforced by a database index), and <see cref="Seats"/> caps the guest count of a reservation.
/// A table never moves to another restaurant.
/// </summary>
public class Table
{
    public const int MaxNumber = 10_000;
    public const int MaxSeats = 50;

    public int Id { get; private set; }
    public int RestaurantId { get; private set; }
    public int Number { get; private set; }
    public int Seats { get; private set; }

    private Table() { } // EF Core

    public static Table Create(int restaurantId, int number, int seats)
    {
        var table = new Table { RestaurantId = Guard.Id(restaurantId, nameof(RestaurantId)) };
        table.Update(number, seats);
        return table;
    }

    public void Update(int number, int seats)
    {
        Number = Guard.InRange(number, nameof(Number), 1, MaxNumber);
        Seats = Guard.InRange(seats, nameof(Seats), 1, MaxSeats);
    }
}
