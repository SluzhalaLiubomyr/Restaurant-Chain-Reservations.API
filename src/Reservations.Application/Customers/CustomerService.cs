using Microsoft.EntityFrameworkCore;
using Reservations.Application.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Application.Customers;

/// <summary>Customers of the chain, identified by phone.</summary>
public sealed class CustomerService(AppDbContext db)
{
    public async Task<PagedResponse<CustomerResponse>> ListAsync(CustomerListQuery query, CancellationToken ct)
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

    public async Task<CustomerResponse> GetAsync(int id, CancellationToken ct) =>
        CustomerResponse.From(await FindAsync(id, ct, tracking: false));

    public async Task<CustomerResponse> CreateAsync(CustomerRequest request, CancellationToken ct)
    {
        var customer = Customer.Create(request.Name, request.Phone);
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
        return CustomerResponse.From(customer);
    }

    public async Task<CustomerResponse> UpdateAsync(int id, CustomerRequest request, CancellationToken ct)
    {
        var customer = await FindAsync(id, ct);
        customer.Update(request.Name, request.Phone);
        await db.SaveChangesAsync(ct);
        return CustomerResponse.From(customer);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var customer = await FindAsync(id, ct);
        db.Customers.Remove(customer);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Customer> FindAsync(int id, CancellationToken ct, bool tracking = true)
    {
        var query = tracking ? db.Customers : db.Customers.AsNoTracking();
        return await query.FirstOrDefaultAsync(c => c.Id == id, ct)
               ?? throw new NotFoundException(nameof(Customer), id);
    }

    /// <summary>Escapes LIKE wildcards so the search text is matched literally.</summary>
    private static string EscapeLike(string text) =>
        text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
