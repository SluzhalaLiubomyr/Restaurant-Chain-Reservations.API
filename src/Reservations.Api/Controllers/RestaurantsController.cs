using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reservations.Api.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Api.Controllers;

/// <summary>Restaurants of the chain and their opening hours.</summary>
[ApiController]
[Route("restaurants")]
[Produces("application/json")]
public sealed class RestaurantsController(AppDbContext db) : ControllerBase
{
    /// <summary>Lists all restaurants, ordered by id.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<RestaurantResponse>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<RestaurantResponse>> List(CancellationToken ct)
    {
        var restaurants = await db.Restaurants.AsNoTracking().OrderBy(r => r.Id).ToListAsync(ct);
        return restaurants.Select(RestaurantResponse.From).ToList();
    }

    /// <summary>Gets one restaurant.</summary>
    /// <param name="id">Restaurant id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetRestaurant))]
    [ProducesResponseType<RestaurantResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<RestaurantResponse> GetRestaurant(int id, CancellationToken ct) =>
        RestaurantResponse.From(await Find(id, ct, tracking: false));

    /// <summary>Creates a restaurant.</summary>
    /// <remarks>Opening hours may run past midnight, e.g. 18:00–02:00.</remarks>
    [HttpPost]
    [ProducesResponseType<RestaurantResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RestaurantResponse>> Create(RestaurantRequest request, CancellationToken ct)
    {
        var restaurant = Restaurant.Create(request.Name, request.Address, request.OpenTime!.Value, request.CloseTime!.Value);
        db.Restaurants.Add(restaurant);
        await db.SaveChangesAsync(ct);

        return CreatedAtRoute(nameof(GetRestaurant), new { id = restaurant.Id }, RestaurantResponse.From(restaurant));
    }

    /// <summary>Updates a restaurant's name, address and opening hours.</summary>
    /// <param name="id">Restaurant id.</param>
    /// <param name="request">New values.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPut("{id:int}")]
    [ProducesResponseType<RestaurantResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<RestaurantResponse> Update(int id, RestaurantRequest request, CancellationToken ct)
    {
        var restaurant = await Find(id, ct);
        restaurant.Update(request.Name, request.Address, request.OpenTime!.Value, request.CloseTime!.Value);
        await db.SaveChangesAsync(ct);
        return RestaurantResponse.From(restaurant);
    }

    /// <summary>Deletes a restaurant that has no dependent data.</summary>
    /// <remarks>Returns 409 if tables, staff, menu items or reservations still reference it.</remarks>
    /// <param name="id">Restaurant id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var restaurant = await Find(id, ct);
        db.Restaurants.Remove(restaurant);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Restaurant> Find(int id, CancellationToken ct, bool tracking = true)
    {
        var query = tracking ? db.Restaurants : db.Restaurants.AsNoTracking();
        return await query.FirstOrDefaultAsync(r => r.Id == id, ct)
               ?? throw new NotFoundException(nameof(Restaurant), id);
    }
}
