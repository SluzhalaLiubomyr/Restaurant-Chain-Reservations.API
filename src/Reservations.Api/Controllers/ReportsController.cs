using Microsoft.AspNetCore.Mvc;
using Reservations.Api.Contracts;
using Reservations.Api.Persistence;
using Reservations.Infrastructure.Persistence;
using Reservations.Infrastructure.Reports;

namespace Reservations.Api.Controllers;

/// <summary>Owner reports, read-only.</summary>
/// <remarks>
/// Only Closed orders count, and an order falls in the period of the day it was closed (Europe/Kyiv local time),
/// not the day it was opened. Money is UAH after the loyalty discount.
/// </remarks>
[ApiController]
[Route("reports")]
[Produces("application/json")]
public sealed class ReportsController(AppDbContext db, ReportQueries reports) : ControllerBase
{
    /// <summary>A restaurant's revenue for a range of days: the sum of closed order totals after discount.</summary>
    /// <remarks>Both days are inclusive. Returns 404 for an unknown restaurant and 400 when <c>from</c> is after <c>to</c>.</remarks>
    /// <param name="query">Restaurant and the first and last day of the period.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("revenue")]
    [ProducesResponseType<RevenueReport>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<RevenueReport> Revenue([FromQuery] ReportPeriodQuery query, CancellationToken ct)
    {
        var restaurantId = query.RestaurantId!.Value;
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var row = await reports.RevenueAsync(restaurantId, query.FromStart(), query.ToExclusive(), ct);
        return new RevenueReport(restaurantId, query.From!.Value, query.To!.Value, row.OrderCount, row.Revenue);
    }

    /// <summary>Order count and average check of each waiter of a restaurant for a range of days.</summary>
    /// <remarks>
    /// Lists every waiter with at least one closed order in the period, highest average first.
    /// Both days are inclusive. Returns 404 for an unknown restaurant and 400 when <c>from</c> is after <c>to</c>.
    /// </remarks>
    /// <param name="query">Restaurant and the first and last day of the period.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("average-check-by-waiter")]
    [ProducesResponseType<IReadOnlyList<WaiterAverageCheck>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<WaiterAverageCheck>> AverageCheckByWaiter(
        [FromQuery] ReportPeriodQuery query, CancellationToken ct)
    {
        var restaurantId = query.RestaurantId!.Value;
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var rows = await reports.AverageCheckByWaiterAsync(restaurantId, query.FromStart(), query.ToExclusive(), ct);
        return rows.Select(r => new WaiterAverageCheck(r.WaiterId, r.WaiterName, r.OrderCount, r.AverageCheck)).ToList();
    }

    /// <summary>A restaurant's top 10 dishes by quantity sold in a month.</summary>
    /// <remarks>
    /// At most 10 rows, highest quantity first (ties by menu item id).
    /// Returns 404 for an unknown restaurant and 400 for an invalid year or month.
    /// </remarks>
    /// <param name="query">Restaurant, year and month.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("top-dishes")]
    [ProducesResponseType<IReadOnlyList<TopDish>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<TopDish>> TopDishes([FromQuery] ReportMonthQuery query, CancellationToken ct)
    {
        var restaurantId = query.RestaurantId!.Value;
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var rows = await reports.TopDishesAsync(restaurantId, query.MonthStart(), query.MonthEnd(), ct);
        return rows.Select(r => new TopDish(r.MenuItemId, r.Name, r.Quantity)).ToList();
    }
}
