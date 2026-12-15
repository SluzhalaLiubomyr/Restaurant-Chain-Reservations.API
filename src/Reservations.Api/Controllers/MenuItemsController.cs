using Microsoft.AspNetCore.Mvc;
using Reservations.Application.Contracts;
using Reservations.Application.MenuItems;

namespace Reservations.Api.Controllers;

/// <summary>The menu of a restaurant.</summary>
[ApiController]
[Route("restaurants/{restaurantId:int}/menu-items")]
[Produces("application/json")]
public sealed class MenuItemsController(MenuItemService menuItems) : ControllerBase
{
    /// <summary>Lists the restaurant's menu, ordered by category and name.</summary>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="isAvailable">Optional: only available (true) or only unavailable (false) dishes.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<MenuItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<MenuItemResponse>> List(int restaurantId, bool? isAvailable, CancellationToken ct) =>
        menuItems.ListAsync(restaurantId, isAvailable, ct);

    /// <summary>Gets one menu item of the restaurant.</summary>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="id">Menu item id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetMenuItem))]
    [ProducesResponseType<MenuItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<MenuItemResponse> GetMenuItem(int restaurantId, int id, CancellationToken ct) =>
        menuItems.GetAsync(restaurantId, id, ct);

    /// <summary>Adds a dish to the restaurant's menu.</summary>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="request">Dish details.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost]
    [ProducesResponseType<MenuItemResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<MenuItemResponse>> Create(int restaurantId, MenuItemRequest request, CancellationToken ct)
    {
        var item = await menuItems.CreateAsync(restaurantId, request, ct);
        return CreatedAtRoute(nameof(GetMenuItem), new { restaurantId, id = item.Id }, item);
    }

    /// <summary>Updates a dish, including its price and availability.</summary>
    /// <remarks>Orders that already contain the dish keep the price it had when it was added.</remarks>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="id">Menu item id.</param>
    /// <param name="request">New values.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPut("{id:int}")]
    [ProducesResponseType<MenuItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<MenuItemResponse> Update(int restaurantId, int id, MenuItemRequest request, CancellationToken ct) =>
        menuItems.UpdateAsync(restaurantId, id, request, ct);

    /// <summary>Deletes a dish that has never been ordered.</summary>
    /// <remarks>Returns 409 if any order line references the dish; mark it unavailable instead.</remarks>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="id">Menu item id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int restaurantId, int id, CancellationToken ct)
    {
        await menuItems.DeleteAsync(restaurantId, id, ct);
        return NoContent();
    }
}
