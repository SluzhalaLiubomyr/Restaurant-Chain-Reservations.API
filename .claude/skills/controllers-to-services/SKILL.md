---
name: controllers-to-services
description: Moves all logic out of the ASP.NET Core controllers in src/Reservations.Api/Controllers into service classes in a Reservations.Application project, so every action just calls a service. Use when the user asks to thin out controllers, extract a service layer, move logic or AppDbContext queries out of controllers, or refactor a specific controller (Orders, Reservations, Reports...) into a service.
---

# Controllers to services

Target: every controller action is one call to a service. The HTTP contract (routes, status codes, response
bodies, Swagger docs) stays exactly the same, and the existing tests pass without being edited.

## Where things go

| Concern | Lives in |
|---|---|
| Routing, `[Http*]`, `[ProducesResponseType]`, XML docs, `CreatedAtRoute`/`NoContent` | Controller (Api) |
| Request/response records (`Contracts/*`) | `Reservations.Application/Contracts` (moved from Api) |
| Loading entities, queries, paging, calling domain methods, `SaveChangesAsync`, mapping to responses | Service (Application) |
| Business rules (`Order.Close`, `ReservationRules`...) | Domain: **do not move them into services** (DECISIONS.md #4) |
| Exception → ProblemDetails (404/409/422) | `GlobalExceptionHandler` (Api), unchanged |
| Report SQL (`ReportQueries`) | Infrastructure, unchanged; the service calls it |

Conventions: `public sealed class OrderService(AppDbContext db, TimeProvider clock)`, a concrete class with no
interface, registered as scoped. Methods are `async`, end in `Async` and take a `CancellationToken ct` last.
Services throw the domain's `NotFoundException`/`BusinessRuleException`. They never return `IActionResult`
and never reference ASP.NET types.

## Workflow

Copy this checklist and tick it off:

```
- [ ] 1. Baseline: `dotnet build` and the tests are green before any change
- [ ] 2. Scaffold Reservations.Application (first run only; see REFERENCE.md § Scaffold)
- [ ] 3. Move Contracts/ to Application (first run only)
- [ ] 4. For each controller in scope:
        - [ ] create <Name>Service, move the action bodies and private helpers into it
        - [ ] rewrite actions as one-line calls; keep attributes and XML docs
        - [ ] register the service in AddApplication()
        - [ ] dotnet build
- [ ] 5. Grep check: no AppDbContext, EF calls or helpers left in Controllers/
- [ ] 6. Run all tests; fix the code, never the tests
- [ ] 7. Diff swagger.json before/after: it must be identical
- [ ] 8. Update DECISIONS.md
```

If the user names one controller, do only that one (steps 2–3 still run first if needed). Otherwise do all
of them, smallest first: Restaurants, Tables, MenuItems, Employees, Customers, Availability, Reports,
Reservations, Orders.

### Moving an action

1. Copy the action body into a service method. Parameters are the route values, the request/query record and `ct`.
2. Move the controller's private helpers too (`FindForUpdateAsync`, `SaveOrderAsync`, `ToResponseAsync`), and
   the `AppDbContextExtensions` helpers into `Reservations.Application/Common`.
3. Keep the comments that explain *why* (xmin checks, Restrict FKs, half-open ranges). They move with the code.
4. The return type is the response record, `PagedResponse<T>`, or `Task` for deletes.
5. HTTP-specific results stay in the controller:
   ```csharp
   var order = await orders.CreateAsync(reservationId, request, ct);
   return CreatedAtRoute(nameof(GetOrder), new { id = order.Id }, order);
   ```

### Step 5: grep check

```bash
grep -nE "AppDbContext|\.Where\(|FirstOrDefault|SaveChanges|AsNoTracking|private .*Async|throw new" src/Reservations.Api/Controllers
```

It must print nothing. Each controller's constructor takes only services.

### Steps 6–7: verify

```bash
dotnet build RestaurantReservations.sln          # warnings are errors
dotnet test RestaurantReservations.sln           # or: docker compose run --rm --build test-api
```

To diff Swagger, save `/swagger/v1/swagger.json` from a run before the change and one after, then compare them.
Schema names and descriptions must not change: the web client is generated from this file.

### Step 8: DECISIONS.md

Update decision #3 (it says "a service layer would be the next step") and add a new numbered decision:
**Chosen** service layer in `Reservations.Application`, **Options** keep `AppDbContext` in controllers / MediatR
/ repositories, **Why**, **Trade-off**. Use the same format and plain style as the other entries.

## Pitfalls

See [REFERENCE.md](REFERENCE.md) for the scaffold commands, a full before/after of `OrdersController.Create`,
and these pitfalls in detail. In short: update the Dockerfile, the `.sln` and the Swagger XML docs whenever a
project is added; don't touch the domain; keep `TimeProvider` injected, not `DateTime.Now`.
