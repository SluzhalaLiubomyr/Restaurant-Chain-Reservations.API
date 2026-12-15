using Microsoft.AspNetCore.Mvc;
using Reservations.Application.Contracts;
using Reservations.Application.Employees;
using Reservations.Domain.Entities;

namespace Reservations.Api.Controllers;

/// <summary>Staff of the chain: waiters and managers, each at one restaurant.</summary>
[ApiController]
[Route("employees")]
[Produces("application/json")]
public sealed class EmployeesController(EmployeeService employees) : ControllerBase
{
    /// <summary>Lists employees, optionally for one restaurant and/or position, ordered by id.</summary>
    /// <param name="restaurantId">Optional restaurant filter; an unknown restaurant returns 404.</param>
    /// <param name="position">Optional position filter: Waiter or Manager.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<EmployeeResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<EmployeeResponse>> List(int? restaurantId, EmployeePosition? position, CancellationToken ct) =>
        employees.ListAsync(restaurantId, position, ct);

    /// <summary>Gets one employee.</summary>
    /// <param name="id">Employee id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetEmployee))]
    [ProducesResponseType<EmployeeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<EmployeeResponse> GetEmployee(int id, CancellationToken ct) => employees.GetAsync(id, ct);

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
        var employee = await employees.CreateAsync(request, ct);
        return CreatedAtRoute(nameof(GetEmployee), new { id = employee.Id }, employee);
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
    public Task<EmployeeResponse> Update(int id, EmployeeRequest request, CancellationToken ct) =>
        employees.UpdateAsync(id, request, ct);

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
        await employees.DeleteAsync(id, ct);
        return NoContent();
    }
}
