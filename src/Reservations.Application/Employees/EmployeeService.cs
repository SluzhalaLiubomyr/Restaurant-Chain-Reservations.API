using Microsoft.EntityFrameworkCore;
using Reservations.Application.Common;
using Reservations.Application.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Application.Employees;

/// <summary>Staff of the chain: waiters and managers, each at one restaurant.</summary>
public sealed class EmployeeService(AppDbContext db)
{
    public async Task<IReadOnlyList<EmployeeResponse>> ListAsync(
        int? restaurantId, EmployeePosition? position, CancellationToken ct)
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

    public async Task<EmployeeResponse> GetAsync(int id, CancellationToken ct) =>
        EmployeeResponse.From(await FindAsync(id, ct, tracking: false));

    public async Task<EmployeeResponse> CreateAsync(EmployeeRequest request, CancellationToken ct)
    {
        await db.EnsureRestaurantExistsAsync(request.RestaurantId!.Value, ct);

        var employee = Employee.Create(request.Name, request.RestaurantId.Value, request.Position!.Value);
        db.Employees.Add(employee);
        await db.SaveChangesAsync(ct);
        return EmployeeResponse.From(employee);
    }

    public async Task<EmployeeResponse> UpdateAsync(int id, EmployeeRequest request, CancellationToken ct)
    {
        var employee = await FindAsync(id, ct);
        await db.EnsureRestaurantExistsAsync(request.RestaurantId!.Value, ct);

        employee.Update(request.Name, request.RestaurantId.Value, request.Position!.Value);
        await db.SaveChangesAsync(ct);
        return EmployeeResponse.From(employee);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var employee = await FindAsync(id, ct);
        db.Employees.Remove(employee);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Employee> FindAsync(int id, CancellationToken ct, bool tracking = true)
    {
        var query = tracking ? db.Employees : db.Employees.AsNoTracking();
        return await query.FirstOrDefaultAsync(e => e.Id == id, ct)
               ?? throw new NotFoundException(nameof(Employee), id);
    }
}
