# Reference

## Scaffold

```bash
dotnet new classlib -n Reservations.Application -o src/Reservations.Application
rm src/Reservations.Application/Class1.cs
dotnet sln RestaurantReservations.sln add src/Reservations.Application --solution-folder src
dotnet add src/Reservations.Application reference src/Reservations.Domain src/Reservations.Infrastructure
dotnet add src/Reservations.Api reference src/Reservations.Application
```

Then in `Reservations.Application.csproj`:
- delete `<TargetFramework>`, `<Nullable>` and `<ImplicitUsings>` (they come from `Directory.Build.props`)
- add `<GenerateDocumentationFile>true</GenerateDocumentationFile>` and `<NoWarn>$(NoWarn);1591</NoWarn>`, as in Api
- add `<FrameworkReference Include="Microsoft.AspNetCore.App" />` **only** if a contract needs an ASP.NET
  type. Prefer not to need one.

Add `src/Reservations.Application/DependencyInjection.cs`:

```csharp
namespace Reservations.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<OrderService>();
        // one line per service
        return services;
    }
}
```

Call it in `Program.cs` right after `AddInfrastructure(...)`.

## Must-update files when a project is added

| File | Change |
|---|---|
| `Dockerfile` (build stage) | `COPY src/Reservations.Application/Reservations.Application.csproj src/Reservations.Application/` before `dotnet restore`; otherwise the Docker build and `test-api` fail |
| `RestaurantReservations.sln` | done by `dotnet sln add` |
| `Program.cs` Swagger setup | add `options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, "Reservations.Application.xml"));`, otherwise the contract descriptions disappear from Swagger and from the generated web client |
| `README.md` project table | add a row for `src/Reservations.Application` |

## Moving Contracts

- Move `src/Reservations.Api/Contracts/*.cs` to `src/Reservations.Application/Contracts/`.
- Change the namespace `Reservations.Api.Contracts` to `Reservations.Application.Contracts` and fix the `using`s.
- Keep the type names: Swashbuckle names schemas by type name, so `swagger.json` stays the same.
- `[Required]`/`[Range]` come from `System.ComponentModel.DataAnnotations` and work from a class library.
  `[ApiController]` still validates them and returns 400.

## Before / after: `OrdersController.Create`

Before (controller):

```csharp
public sealed class OrdersController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    public async Task<ActionResult<OrderResponse>> Create(int reservationId, CreateOrderRequest request, CancellationToken ct)
    {
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                          ?? throw new NotFoundException(nameof(Reservation), reservationId);
        // ... load restaurant, waiter, loyalty visits ...
        var order = Order.Create(reservation, restaurant, waiter, completedVisits, clock);
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        return CreatedAtRoute(nameof(GetOrder), new { id = order.Id }, await ToResponseAsync(order, ct));
    }
}
```

After (service):

```csharp
namespace Reservations.Application.Orders;

/// <summary>Opens, edits and closes orders. Rules are on <see cref="Order"/>; this loads and saves.</summary>
public sealed class OrderService(AppDbContext db, TimeProvider clock)
{
    public async Task<OrderResponse> CreateAsync(int reservationId, CreateOrderRequest request, CancellationToken ct)
    {
        // Tracked, so its xmin is checked when the order is saved.
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                          ?? throw new NotFoundException(nameof(Reservation), reservationId);
        // ... identical body ...
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(order, ct);
    }

    private async Task<OrderResponse> ToResponseAsync(Order order, CancellationToken ct) { /* moved as-is */ }
}
```

After (controller: attributes and XML docs unchanged):

```csharp
public sealed class OrdersController(OrderService orders) : ControllerBase
{
    /// <summary>Opens an order for a reservation, served by a waiter.</summary>
    /// ... (all existing docs and [ProducesResponseType] attributes) ...
    public async Task<ActionResult<OrderResponse>> Create(int reservationId, CreateOrderRequest request, CancellationToken ct)
    {
        var order = await orders.CreateAsync(reservationId, request, ct);
        return CreatedAtRoute(nameof(GetOrder), new { id = order.Id }, order);
    }

    public Task<OrderResponse> GetOrder(int id, CancellationToken ct) => orders.GetAsync(id, ct);

    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await orders.DeleteAsync(id, ct);
        return NoContent();
    }
}
```

## Pitfalls

- **Behaviour must not change.** Keep each query, the `AsNoTracking`/tracked choice and the order of
  checks. The order of the checks decides which error (404 or 422) a request gets.
- **Concurrency.** `SaveOrderAsync` marks `Status` as modified so the `xmin` check runs. Move it unchanged.
  `DbUpdateConcurrencyException` still reaches `GlobalExceptionHandler` and becomes 409.
- **One SaveChanges per action.** Don't split a save in two when moving code. The order and reservation
  updates must stay in one transaction.
- **Request-only validation** (`[Required]`, `!.Value` on nullable ids) is safe in services because
  `[ApiController]` rejects invalid bodies first. Keep the `!.Value` unwraps as they are.
- **Query records with helpers** (`query.Skip`, `ReportPeriodQuery.FromStart()`) move with Contracts. Leave them as they are.
- **Don't add** interfaces, repositories, MediatR, AutoMapper or a `Result<T>` type. Exceptions already map to
  HTTP statuses.
- **Existing tests** are in `tests/Reservations.Api.Tests` and go through HTTP, so they shouldn't need edits.
  If one fails, the refactor changed behaviour: fix the service.
