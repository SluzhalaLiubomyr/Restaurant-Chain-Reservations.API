using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reservations.Api.Contracts;
using Reservations.Api.Persistence;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Api.Controllers;

/// <summary>Staff of the chain: waiters and managers, each at one restaurant.</summary>
[ApiController]
[Route("employees")]
[Produces("application/json")]
public sealed class EmployeesController(AppDbContext db) : ControllerBase
{
    /// <summary>Lists employees, optionally for one restaurant and/or position, ordered by id.</summary>
    /// <param name="restaurantId">Optional restaurant filter; an unknown restaurant returns 404.</param>
    /// <param name="position">Optional position filter: Waiter or Manager.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<EmployeeResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<EmployeeResponse>> List(int? restaurantId, EmployeePosition? position, CancellationToken ct)
    {
        var query = db.Employees.AsNoTracking();

        if (restaurantId is not null)
        {
            await db.EnsureRestaurantExistsAsync(restaurantId.Value, ct);
            query = query.Where(e => e.RestaurantId == restaurantId);
        }
        if (position is not null)
            query = query.Where(e => e.Position == position);

        var employees = await query.OrderBy(e => e.Id).ToListAsync(ct);
        return employees.Select(EmployeeResponse.From).ToList();
    }

    /// <summary>Gets one employee.</summary>
    /// <param name="id">Employee id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetEmployee))]
    [ProducesResponseType<EmployeeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<EmployeeResponse> GetEmployee(int id, CancellationToken ct) =>
        EmployeeResponse.From(await Find(id, ct, tracking: false));

    /// <summary>Hires an employee at a restaurant.</summary>
    /// <param name="request">Name, restaurant and position.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost]
    [ProducesResponseType<EmployeeResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<EmployeeResponse>> Create(EmployeeRequest request, CancellationToken ct)
    {
        await db.EnsureRestaurantExistsAsync(request.RestaurantId!.Value, ct);

        var employee = Employee.Create(request.Name, request.RestaurantId.Value, request.Position!.Value);
        db.Employees.Add(employee);
        await db.SaveChangesAsync(ct);

        return CreatedAtRoute(nameof(GetEmployee), new { id = employee.Id }, EmployeeResponse.From(employee));
    }

    /// <summary>Updates an employee's name, restaurant or position.</summary>
    /// <param name="id">Employee id.</param>
    /// <param name="request">New values.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPut("{id:int}")]
    [ProducesResponseType<EmployeeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<EmployeeResponse> Update(int id, EmployeeRequest request, CancellationToken ct)
    {
        var employee = await Find(id, ct);
        await db.EnsureRestaurantExistsAsync(request.RestaurantId!.Value, ct);

        employee.Update(request.Name, request.RestaurantId.Value, request.Position!.Value);
        await db.SaveChangesAsync(ct);
        return EmployeeResponse.From(employee);
    }

    /// <summary>Deletes an employee who has served no orders.</summary>
    /// <remarks>Returns 409 if any order still references the employee as its waiter.</remarks>
    /// <param name="id">Employee id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var employee = await Find(id, ct);
        db.Employees.Remove(employee);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Employee> Find(int id, CancellationToken ct, bool tracking = true)
    {
        var query = tracking ? db.Employees : db.Employees.AsNoTracking();
        return await query.FirstOrDefaultAsync(e => e.Id == id, ct)
               ?? throw new NotFoundException(nameof(Employee), id);
    }
}
