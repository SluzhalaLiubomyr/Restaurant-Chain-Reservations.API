using Microsoft.AspNetCore.Mvc;
using Reservations.Application.Contracts;
using Reservations.Application.Restaurants;

namespace Reservations.Api.Controllers;

/// <summary>Restaurants of the chain and their opening hours.</summary>
[ApiController]
[Route("restaurants")]
[Produces("application/json")]
public sealed class RestaurantsController(RestaurantService restaurants) : ControllerBase
{
    /// <summary>Lists all restaurants, ordered by id.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<RestaurantResponse>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<RestaurantResponse>> List(CancellationToken ct) => restaurants.ListAsync(ct);

    /// <summary>Gets one restaurant.</summary>
    /// <param name="id">Restaurant id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetRestaurant))]
    [ProducesResponseType<RestaurantResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<RestaurantResponse> GetRestaurant(int id, CancellationToken ct) => restaurants.GetAsync(id, ct);

    /// <summary>Creates a restaurant.</summary>
    /// <remarks>Opening hours may run past midnight, e.g. 18:00–02:00.</remarks>
    [HttpPost]
    [ProducesResponseType<RestaurantResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RestaurantResponse>> Create(RestaurantRequest request, CancellationToken ct)
    {
        var restaurant = await restaurants.CreateAsync(request, ct);
        return CreatedAtRoute(nameof(GetRestaurant), new { id = restaurant.Id }, restaurant);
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
    public Task<RestaurantResponse> Update(int id, RestaurantRequest request, CancellationToken ct) =>
        restaurants.UpdateAsync(id, request, ct);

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
        await restaurants.DeleteAsync(id, ct);
        return NoContent();
    }
}
