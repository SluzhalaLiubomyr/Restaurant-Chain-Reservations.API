using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reservations.Api.Contracts;
using Reservations.Api.Persistence;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Api.Controllers;

/// <summary>The menu of a restaurant.</summary>
[ApiController]
[Route("restaurants/{restaurantId:int}/menu-items")]
[Produces("application/json")]
public sealed class MenuItemsController(AppDbContext db) : ControllerBase
{
    /// <summary>Lists the restaurant's menu, ordered by category and name.</summary>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="isAvailable">Optional: only available (true) or only unavailable (false) dishes.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<MenuItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<MenuItemResponse>> List(int restaurantId, bool? isAvailable, CancellationToken ct)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var query = db.MenuItems.AsNoTracking().Where(m => m.RestaurantId == restaurantId);
        if (isAvailable is not null)
            query = query.Where(m => m.IsAvailable == isAvailable);

        var items = await query.OrderBy(m => m.Category).ThenBy(m => m.Name).ThenBy(m => m.Id).ToListAsync(ct);
        return items.Select(MenuItemResponse.From).ToList();
    }

    /// <summary>Gets one menu item of the restaurant.</summary>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="id">Menu item id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetMenuItem))]
    [ProducesResponseType<MenuItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<MenuItemResponse> GetMenuItem(int restaurantId, int id, CancellationToken ct) =>
        MenuItemResponse.From(await Find(restaurantId, id, ct, tracking: false));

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
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var item = MenuItem.Create(restaurantId, request.Name, request.Category, request.Price!.Value, request.IsAvailable);
        db.MenuItems.Add(item);
        await db.SaveChangesAsync(ct);

        return CreatedAtRoute(nameof(GetMenuItem), new { restaurantId, id = item.Id }, MenuItemResponse.From(item));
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
    public async Task<MenuItemResponse> Update(int restaurantId, int id, MenuItemRequest request, CancellationToken ct)
    {
        var item = await Find(restaurantId, id, ct);
        item.Update(request.Name, request.Category, request.Price!.Value, request.IsAvailable);
        await db.SaveChangesAsync(ct);
        return MenuItemResponse.From(item);
    }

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
        var item = await Find(restaurantId, id, ct);
        db.MenuItems.Remove(item);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<MenuItem> Find(int restaurantId, int id, CancellationToken ct, bool tracking = true)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);
        var query = tracking ? db.MenuItems : db.MenuItems.AsNoTracking();
        return await query.FirstOrDefaultAsync(m => m.Id == id && m.RestaurantId == restaurantId, ct)
               ?? throw new NotFoundException(nameof(MenuItem), id);
    }
}
