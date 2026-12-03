using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reservations.Api.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Api.Controllers;

/// <summary>Customers of the chain, identified by phone.</summary>
[ApiController]
[Route("customers")]
[Produces("application/json")]
public sealed class CustomersController(AppDbContext db) : ControllerBase
{
    /// <summary>Lists customers page by page, ordered by id.</summary>
    /// <param name="query">Optional search text, page and page size (at most 100).</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType<PagedResponse<CustomerResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<PagedResponse<CustomerResponse>> List([FromQuery] CustomerListQuery query, CancellationToken ct)
    {
        var customers = db.Customers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var text = EscapeLike(query.Search.Trim());
            customers = customers.Where(c =>
                EF.Functions.ILike(c.Name, "%" + text + "%") || EF.Functions.Like(c.Phone, text + "%"));
        }

        var total = await customers.CountAsync(ct);
        var items = await customers
            .OrderBy(c => c.Id)
            .Skip(query.Skip)
            .Take(query.PageSize)
            .Select(c => new CustomerResponse(c.Id, c.Name, c.Phone))
            .ToListAsync(ct);

        return new PagedResponse<CustomerResponse>(items, query.Page, query.PageSize, total);
    }

    /// <summary>Gets one customer.</summary>
    /// <param name="id">Customer id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetCustomer))]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<CustomerResponse> GetCustomer(int id, CancellationToken ct) =>
        CustomerResponse.From(await Find(id, ct, tracking: false));

    /// <summary>Registers a customer.</summary>
    /// <remarks>The phone must be unique; a duplicate returns 409.</remarks>
    /// <param name="request">Name and phone.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<CustomerResponse>> Create(CustomerRequest request, CancellationToken ct)
    {
        var customer = Customer.Create(request.Name, request.Phone);
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);

        return CreatedAtRoute(nameof(GetCustomer), new { id = customer.Id }, CustomerResponse.From(customer));
    }

    /// <summary>Updates a customer's name and phone.</summary>
    /// <param name="id">Customer id.</param>
    /// <param name="request">New values.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPut("{id:int}")]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<CustomerResponse> Update(int id, CustomerRequest request, CancellationToken ct)
    {
        var customer = await Find(id, ct);
        customer.Update(request.Name, request.Phone);
        await db.SaveChangesAsync(ct);
        return CustomerResponse.From(customer);
    }

    /// <summary>Deletes a customer who has no reservations.</summary>
    /// <remarks>Returns 409 if any reservation still references the customer.</remarks>
    /// <param name="id">Customer id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var customer = await Find(id, ct);
        db.Customers.Remove(customer);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Customer> Find(int id, CancellationToken ct, bool tracking = true)
    {
        var query = tracking ? db.Customers : db.Customers.AsNoTracking();
        return await query.FirstOrDefaultAsync(c => c.Id == id, ct)
               ?? throw new NotFoundException(nameof(Customer), id);
    }

    /// <summary>Escapes LIKE wildcards so the search text is matched literally.</summary>
    private static string EscapeLike(string text) =>
        text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
