# Plan: Restaurant Chain Reservations API

## Context
The working directory is empty. We're building this from scratch to the spec: an ASP.NET Core Web API for a restaurant chain with these parts:
- CRUD for 7 entities
- table availability search
- reservation and order lifecycles enforcing 10 business rules
- 3 owner reports
- a seeder for large data volumes
- Docker Compose that starts everything with one command
- unit tests for the business rules

## Stack & assumptions
- **.NET 10 (LTS)**, ASP.NET Core Web API with controllers, **EF Core 10 + Npgsql**, **PostgreSQL 17**, Swashbuckle/Swagger UI, xUnit.
- **Time:** every restaurant runs in one zone, `Europe/Kyiv`. Reservation times are stored as local `timestamp without time zone`. "Now" comes from an injected `TimeProvider`, so tests can control the clock.
- **Opening hours:** one `OpenTime`/`CloseTime` pair (`TimeOnly`) per restaurant, the same every day. If `CloseTime <= OpenTime`, the restaurant closes after midnight, and the code handles that.
- **Money:** `numeric(12,2)` and `decimal`, rounded with `MidpointRounding.AwayFromZero`.
- **When a reservation is "completed":** closing its order marks the reservation Completed. There is also an explicit `POST /reservations/{id}/complete`.
- **When the discount is applied:** it is checked and stored as `DiscountPercent` when the order is **created**. It counts the customer's Completed reservations at that restaurant (5 or more gives 10%). It is not recalculated later.

## Solution layout
```
RestaurantReservations.sln
src/
  Reservations.Domain/          entities, enums, domain rules, DomainException types (no EF deps)
  Reservations.Infrastructure/  AppDbContext, entity configs, migrations, query services for reports
  Reservations.Api/             controllers, DTOs, validation, ProblemDetails mapping, Program.cs
tests/
  Reservations.Domain.Tests/    xUnit unit tests for all 10 business rules
scripts/
  seed.sql                      the seed script (plain PostgreSQL, run with psql)
  seed.sh                       waits for the schema to exist, then runs seed.sql
docker-compose.yml, Dockerfile (api), .dockerignore, README.md
```

## Domain model (Reservations.Domain)
- `Restaurant` (Name, Address, OpenTime, CloseTime)
- `Table` (RestaurantId, Number, Seats). Number is unique within a restaurant.
- `Customer` (Name, Phone). Phone is unique.
- `Employee` (Name, RestaurantId, Position: Waiter|Manager)
- `Reservation` (CustomerId, TableId, StartsAt, Duration, GuestCount, Status). It keeps a denormalized `RestaurantId` to make filtering and reports fast. `EndsAt` is computed.
- `MenuItem` (RestaurantId, Name, Category, Price, IsAvailable)
- `Order` (ReservationId (unique), RestaurantId (copied from the reservation, like on `Reservation`), WaiterId, Status: Open|Closed, DiscountPercent, CreatedAt, ClosedAt, Subtotal, Total). It has a collection of `OrderItem`.
- `OrderItem` (OrderId, MenuItemId, Quantity, UnitPrice). `UnitPrice` is copied from the menu item when the dish is added (rule 8). An order has at most one line per dish, enforced by a unique index on `(order_id, menu_item_id)`.

Business logic lives on the aggregates as methods, so it can be unit-tested without a database:
- `ReservationRules` / `Reservation.Create(...)` checks:
  - rule 1: the reservation is inside opening hours
  - rule 2: guests ≤ seats
  - rule 4: the start is not in the past and is no more than 30 days ahead
- `ReservationRules.Conflicts(existing, candidate)` checks rule 3, with a 15-minute buffer. Two reservations conflict when `a.Start < b.End + 15m && b.Start < a.End + 15m`. Only Created and Confirmed reservations count.
- `Reservation.Confirm()`, `Cancel(now)` (only before the start), `MarkNoShow(now)` (only after the start), `Complete()`. Each one checks that the transition is allowed from the current status (rule 5).
- `Order.Create(reservation, waiter, now, completedCount)` checks rule 6 (the reservation is Confirmed and today is the visit day) and rule 10 (discount).
- `Order.AddItem(menuItem, qty)` checks rule 7 (the dish is available and from the same restaurant), copies the price (rule 8) and merges quantities when the dish is already in the order.
- `Order.RemoveItem(...)` and `Order.Close(now)` respect rule 9 (a closed order cannot change). Every mutating method throws when the order is Closed.
- Any rule violation throws `BusinessRuleException`. A missing entity throws `NotFoundException`.

## Persistence (Reservations.Infrastructure)
- One `AppDbContext` with Fluent configurations, snake_case naming (EFCore.NamingConventions) and enums stored as strings.
- **Overlap safety under concurrency:** the application checks rule 3 first, and the database enforces it as a backstop.
  - A migration enables `btree_gist`.
  - It adds a **Postgres exclusion constraint** on `reservations`: `EXCLUDE USING gist (table_id WITH =, tsrange(starts_at, starts_at + duration + interval '15 min') WITH &&) WHERE (status IN ('Created','Confirmed'))`.
  - The API maps a violation (`23P01`) to 409.
- Indexes:
  - `reservations(restaurant_id, starts_at)`
  - `reservations(table_id, starts_at)`
  - `reservations(customer_id, restaurant_id, status)`
  - `orders(waiter_id, closed_at)`
  - `orders(restaurant_id, closed_at)` (all three reports filter on a restaurant's closed-at range)
  - `order_items(menu_item_id)`
- Optimistic concurrency on `Order` via Postgres `xmin`, so two concurrent item edits can't overwrite each other.
- The API applies migrations at startup (`Database.MigrateAsync()`).

## API (Reservations.Api)
Each entity gets standard CRUD (`GET list` / `GET {id}` / `POST` / `PUT` / `DELETE`):
- `/restaurants`
- `/restaurants/{id}/tables`
- `/customers`
- `/employees`
- `/restaurants/{id}/menu-items`

Deleting an entity that something else still references returns 409.

Reservations:
- `GET /restaurants/{id}/available-tables?date=&time=&duration=&guests=` returns tables that:
  - have enough seats
  - fit inside opening hours
  - have no conflicting active reservation in the range ±15 minutes
- `POST /reservations` (status Created)
- `GET /reservations?restaurantId=&date=&status=&page=&pageSize=`
  - The response has paged items and `totalCount`.
  - Each item includes `customerName` and `tableNumber`, projected with `Select` and no tracking.
- `GET /reservations/{id}`
- `PUT /reservations/{id}` re-checks the rules, ignoring the reservation itself in the conflict check.
- `DELETE /reservations/{id}`
- `POST /reservations/{id}/confirm`, `/cancel`, `/no-show`, `/complete`

Orders:
- `POST /reservations/{id}/order` with body `{ waiterId }`
- `GET /orders?restaurantId=&waiterId=&date=&status=&page=&pageSize=`
- `GET /orders/{id}`
- `POST /orders/{id}/items` with body `{ menuItemId, quantity }`
- `DELETE /orders/{id}/items/{itemId}`
- `POST /orders/{id}/close`
- `PUT` / `DELETE` on orders follow the same rule 9 guard as the item edits.

Reports (only Closed orders count; an order falls in the period of its `closed_at` day; `from` and `to` are inclusive days; the queries live in `Infrastructure/Reports/ReportQueries.cs`):
- `GET /reports/revenue?restaurantId=&from=&to=` returns the order count and the sum of `Total`.
- `GET /reports/average-check-by-waiter?restaurantId=&from=&to=` returns waiter name, order count and average total.
- `GET /reports/top-dishes?restaurantId=&year=&month=` returns the top 10 by `SUM(quantity)`.

Cross-cutting:
- DTOs are records and are validated with DataAnnotations or FluentValidation.
- A global `IExceptionHandler` maps errors to ProblemDetails: `BusinessRuleException` → 422, `NotFoundException` → 404, conflict or concurrency → 409.
- Swagger UI is served at `/swagger`, with XML comments.

## Seed script (scripts/seed.sql)
A plain PostgreSQL script. Every row is generated inside the database with `generate_series`, `random()` and `INSERT ... SELECT`, so nothing passes through the app and the full load takes seconds.

How it runs:
- **Idempotent:** at the top, psql checks `SELECT EXISTS (SELECT 1 FROM restaurants) AS seeded \gset`, and the script runs `\if :seeded ... \quit` to skip if data is already there.
- **All or nothing:** the script is wrapped in `BEGIN ... COMMIT`, so a failure leaves the database empty rather than half-seeded.
- **Repeatable:** `SELECT setseed(0.42)` at the start makes every run produce the same data.
- **Depends on the EF schema:** the script uses the snake_case table and column names from the EF migrations. If the entities change, the script must change with them.
- **No hardcoded ids:** rows look up their parents (tables, waiters, menu items) by querying the rows actually inserted.

What it creates:
- **Restaurants:** 20, with names built from word lists (e.g. "Smak" + city). Opening hours vary per restaurant, but every restaurant is open at least 10:00–23:00.
- **Tables:** 500, 25 per restaurant, numbered 1–25, with 2–8 seats.
- **Employees:** 10 waiters and 2 managers per restaurant. Names are picked at random from about 30 first names and 30 last names.
- **Menu:** 40 items per restaurant, spread over categories (salads, soups, mains, desserts, drinks), with prices between 50.00 and 900.00 UAH and about 10% unavailable.
- **Customers:** 50,000. Names come from the same lists. Phones are unique: `+380` followed by the customer's sequence number, zero-padded to 9 digits.
- **Reservations:** exactly 300,000. Each table has four fixed daily slots (12:00, 14:30, 17:00, 19:30), each 2 hours long. That leaves a 30-minute gap between slots, so seeded bookings can never overlap, even with the 15-minute cleaning buffer.
  - The script builds every slot from 365 days ago to 30 days ahead: 500 tables × 395 days × 4 slots ≈ 790,000. Then it picks 300,000 at random with `ORDER BY random() LIMIT 300000`.
  - Each reservation gets a random customer and 1 to N guests, where N is the table's seats.
  - Past reservations: about 85% Completed, 10% Cancelled, 5% No-show.
  - Today and future reservations: Created or Confirmed.
- **Orders:** every Completed reservation gets one Closed order, served by a random waiter from that restaurant.
  - The discount uses a window function: `count(*) OVER (PARTITION BY customer_id, restaurant_id ORDER BY starts_at ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING)` counts the customer's earlier completed visits there. 5 or more gives 10%.
- **Order items:** 2–6 distinct dishes per order, picked from that restaurant's menu with a `LATERAL` subquery, with quantities 1–3. The menu price is copied into `unit_price` (rule 8). Expect roughly 1 million rows.
- **Totals:** finally, an `UPDATE` sets each order's subtotal from its items and the total after discount, rounded to kopecks with `round(..., 2)`. Then the script runs `ANALYZE` and prints the row counts.
- Historical rows intentionally skip rule 4 (no past dates), because they are data, not API calls.

## Docker
- `docker-compose.yml` has three services:
  - `db`: postgres:17, with a healthcheck and a named volume.
  - `migrate`: the API image run with `--migrate-only`; applies migrations and exits.
  - `api`: a multi-stage .NET 10 build, starts after `migrate` succeeds, listens on port 8080.
  - `seed`: uses the `postgres:17` image only for its `psql` client, with `scripts/` mounted into it. It starts after `migrate` succeeds and runs `seed.sh`, which also waits for the schema when run on its own, skips unless the environment is Development (or `SEED_DATABASE=true`; never Production), then runs `psql -v ON_ERROR_STOP=1 -f seed.sql` and exits.
- The `seed` service waits on the `migrate` service, not on the API, so the API image needs no healthcheck. It doesn't have curl, which a healthcheck would usually need.
- You can also run the script by hand against any database that has the schema: `psql -h localhost -U postgres -d reservations -f scripts/seed.sql`.
- The whole stack starts with `docker compose up --build`, and Swagger is then at `http://localhost:8080/swagger`.

## Tests (Reservations.Domain.Tests)
xUnit tests use `FakeTimeProvider` from Microsoft.Extensions.TimeProvider.Testing. There are one or more test classes per rule:
- the reservation fits opening hours, including the after-midnight case and edge cases at exactly open or close time
- guests vs. seats
- overlap and buffer: 14 minutes apart conflicts, 15 minutes apart is OK, Cancelled and No-show don't block
- past and >30 days are rejected, the 30-day boundary is accepted
- every allowed and forbidden status transition, cancel before vs. after start, no-show before vs. after start
- an order needs a Confirmed reservation on the same day
- unavailable or other-restaurant dishes are rejected
- the price is locked when the menu price changes later
- a closed order is immutable
- the discount at 4 vs. 5 completed reservations, and rounding to kopecks

## Implementation order
1. Create the solution, projects, packages and `.gitignore`. Run `git init`.
2. Write the domain entities and rules, then the unit tests, and make them pass.
3. Write the DbContext, configurations, initial migration and exclusion constraint.
4. Build the API: CRUD, reservation flows, order flows, reports, error handling, Swagger.
5. Write `scripts/seed.sql` and `scripts/seed.sh`.
6. Add the API Dockerfile, the compose file and the README.

## Verification
- Run `dotnet test`. All business-rule tests should be green.
- Run `docker compose up --build`. The db, api and seed services should start, and the seed script should print the row counts: 20 / 500 / 50,000 / 300,000.
- Run `docker compose up` a second time and check the seed script prints that it's skipping, with no duplicate rows.
- Check the seeded data with SQL:
  - no table has two active reservations closer than 15 minutes apart (if one did, the exclusion constraint would have rejected the seed anyway)
  - every Completed reservation has exactly one Closed order
  - every order's total equals its items' sum minus the discount
- In Swagger, run through a full flow:
  1. Search for available tables.
  2. Create and confirm a reservation for today.
  3. Create an order, add dishes, change the menu price, and check the order total does not change.
  4. Close the order, then try to add an item and check it returns 422.
  5. Check the reservation is now Completed.
- Try an overlapping booking (via the API, and by sending two requests at once) and check it returns 409 or 422.
- Call the 3 report endpoints against the seeded data. Check the paged reservation list with filters responds in under about 200 ms.
