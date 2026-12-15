# Key decisions

This file records the main decisions in the project. For each one it gives what was chosen, the other options, and why. The full design is in [PLAN.md](PLAN.md) and the PRDs in [prd/](prd). The phased plans are in [plans/](plans), and the AI session logs in [ai-sessions/](ai-sessions) show the discussions behind these choices.

---

## Frontend

### 1. React + TypeScript + Vite for the admin web UI

- **Chosen:** a React + TypeScript single-page app built with Vite, in `web/`, next to the .NET solution.
- **Options:**
  - **Blazor WebAssembly.** Everything is C#, and the DTOs could be shared with the API. But the first load is heavier and there are fewer ready-made UI components.
  - **Razor Pages / MVC.** Fastest to build inside the existing project. But it makes it easy to query `AppDbContext` directly and skip the API and its rules.
  - **Angular.** Too much framework for three or four screens.
  - **Vue.** About as good a fit as React, with a smaller ecosystem.
- **Why:** the UI is just one more client of the REST API, and it uses the API the way any other client would. The API already publishes an OpenAPI spec, so `openapi-typescript` generates `src/api/schema.d.ts` from it. A breaking API change then fails `npm run build` instead of failing in the browser. React also has the strongest choice of libraries for an admin CRUD UI.

### 2. Supporting frontend choices

| Area                     | Chosen                                                                                                                              | Alternatives                                                | Why                                                                                                                                                          |
| ------------------------ | ----------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Components               | Mantine (core, dates, notifications)                                                                                                | MUI, plain CSS                                              | A complete component set with good date pickers and no design work needed                                                                                    |
| Server state             | TanStack Query                                                                                                                      | Redux, hand-written `useEffect` fetching                    | Caching, invalidation and in-flight state come built in. Every order change returns the full order, which is written straight into the cache with no refetch |
| UI state                 | The URL (restaurant, day, status, page)                                                                                             | A global store                                              | Reloading and sharing links keep the view, and the browser's back button works                                                                               |
| API access               | The browser calls only the relative `/api` path. Vite proxies it in development, and an nginx `web` container proxies it in Compose | Enabling CORS on the API                                    | The API needs no CORS, and both run on one origin                                                                                                            |
| Business rules in the UI | A pure rules module (`canEdit`, `openOrderBlocker`, `closeOrderBlocker`, …) that only decides what to show or disable               | Asking the server first, or duplicating the full validation | Buttons are disabled with a readable reason, and the server stays the authority (422 is still handled)                                                       |
| Money                    | Totals, discount and locked prices come only from server responses                                                                  | Computing them on the client                                | The rounding rules live in one place, the domain                                                                                                             |
| Errors                   | 400 is shown next to the field, 404 shows a not-found screen, 409 notifies and reloads, 422 shows the server `detail` as is         | One generic error toast                                     | Each status calls for a different action from the admin                                                                                                      |
| Tests                    | Vitest + React Testing Library + MSW                                                                                                | Playwright E2E                                              | Fast, runs in CI without a browser, and tests whole flows against a mocked API                                                                               |
| Scope                    | Day view, booking, editing, status actions, orders                                                                                  | Master-data CRUD, reports, auth                             | Covers the admin's daily work. Customers must already exist, and auth is out of scope, so the UI must not be exposed publicly                                |

---

## Backend architecture

### 3. Three projects: Domain, Infrastructure, Api

- **Chosen:**
  - `Reservations.Domain`: entities and rules, with no EF or ASP.NET dependencies.
  - `Reservations.Infrastructure`: DbContext, configurations, migrations and report queries.
  - `Reservations.Api`: controllers, contracts and error handling.
- **Options:**
  - A single API project.
  - Full Clean Architecture with MediatR, CQRS, repositories and a service layer.
- **Why:** the spec asks for unit tests of the business rules. Keeping the rules in a project that doesn't reference EF means they can be tested without a database. Full Clean Architecture was too much ceremony for this scope.
- **Trade-off:** at first, controllers used `AppDbContext` directly. They loaded what the domain needed, called the domain method and saved. Once the controllers grew, this moved into a service layer, a fourth project (decision 21).

### 4. Business rules live on the entities (rich domain model)

- **Chosen:**
  - Entity methods: `Reservation.Create/Update/Confirm/Cancel/MarkNoShow/Complete` and `Order.Create/AddItem/ChangeItemQuantity/RemoveItem/Close/Delete`.
  - Pure rule functions in `ReservationRules` and `OrderRules`.
  - Every setter is private.
- **Options:** plain data classes with the rules in service classes.
- **Why:** each rule is in exactly one place, nothing outside the entity can skip it, and the tests call the same methods the API calls. The availability search reuses the same `Conflicts` and opening-hours checks as booking.

### 5. Controllers instead of Minimal APIs

- **Why:** they are familiar, easy to group, and documented in Swagger through XML comments. Minimal APIs would have meant less boilerplate, but bringing the endpoints up to the same documentation level would have taken more work.

### 6. Errors are typed exceptions, turned into ProblemDetails in one place

- **Chosen:**
  - `BusinessRuleException` → 422
  - `NotFoundException` → 404
  - Unique, foreign-key and exclusion violations and `DbUpdateConcurrencyException` → 409
  - Model validation → 400
  - Everything else → 500
  - All of it goes through `GlobalExceptionHandler`.
- **Options:** a Result pattern; returning 400 for every broken rule.
- **Why:** exceptions are simple at this size, and the domain stays free of HTTP. A separate 422 lets clients tell "your input is malformed" (400) apart from "this is not allowed right now" (422) and "someone else changed it" (409), and the UI reacts to each one differently.

---

## Data and correctness

### 7. No double booking: a check in code plus a PostgreSQL exclusion constraint

- **Chosen:**
  - `ReservationRules.EnsureNoConflict` returns a readable 422.
  - An `EXCLUDE USING gist (table_id WITH =, tsrange(starts_at, starts_at + duration + 15 min) WITH &&) WHERE status IN ('Created','Confirmed')` constraint (with `btree_gist`) is the backstop. A violation (`23P01`) becomes 409.
- **Options:**
  - Only the check in code.
  - A `SERIALIZABLE` transaction.
  - `SELECT … FOR UPDATE` on the table row before checking.
- **Why:** with only the check in code, two requests at the same moment can both pass. The constraint makes the database itself refuse overlapping ranges, including the 15-minute cleaning buffer, without retry loops or lock ordering. The domain check and the constraint use exactly the same formula, so they never disagree.

### 8. Optimistic concurrency on `Order` and `Reservation`, using Postgres `xmin`

- **Chosen:** `xmin` is mapped as a row version (no extra column). A stale write fails with 409 "reload and try again".
  - At first only `Order` had it, so two people editing the same bill can't overwrite each other.
  - Later `Reservation` got it too. This stops two races:
    - Opening an order at the same moment as a cancel or edit could leave a cancelled reservation with an open order.
    - A confirm and a cancel racing each other were last-write-wins.
- **Options:** pessimistic locks; a version column the client sends back (ETag / `If-Match`).
- **Why:** conflicts are rare, and `xmin` costs nothing. The client sends no version token, so the UI's strategy is simply "409 → reload → redo".

### 9. "Has an order" is part of the domain (`Reservation.HasOrder`)

- **Chosen:**
  - A persisted flag that only `Order` sets and clears (internal methods): `Order.Create` sets it, `Order.Delete` clears it.
  - `Update`, `Cancel`, `MarkNoShow` and `Complete` refuse to run while it is set.
- **Options:** the earlier approach, where the controller looked up the order (`EnsureNoOrderAsync`) before each action.
- **Why:** the rule was in the controller, where a new endpoint could forget it. Because the reservation row now really changes when an order is opened, the `xmin` check from decision 8 covers the race without any workaround.

### 10. Time: one zone (Europe/Kyiv), stored as wall-clock time, "now" from `TimeProvider`

- **Chosen:**
  - `timestamp without time zone` holding Kyiv local time.
  - `ChainTime` converts the injected `TimeProvider`'s UTC into Kyiv time.
  - One open/close pair per restaurant, the same every day. A close time at or before the open time means the restaurant closes after midnight.
- **Options:**
  - Store UTC and give each restaurant its own time zone.
  - Opening hours per weekday.
- **Why:** the chain is in one country. Local times keep rules like "fits opening hours" and "on the visit day" readable. `TimeProvider` with `FakeTimeProvider` lets tests freeze the clock at exact boundaries.
- **Trade-off:** around daylight-saving changes, some local times are ambiguous or don't exist. Weekday hours and holidays aren't modelled.

### 11. "Today" means the restaurant's opening day, not the calendar day

- **Chosen:** `Restaurant.OpeningDayOf` assigns the hours after midnight, until closing, to the evening before. Rule 6 (an order can be opened only on the visit day) compares opening days. The web client uses the same rule.
- **Options:** the earlier calendar-date comparison.
- **Why:** at a restaurant open 18:00–02:00, a 00:30 booking belongs to the evening before. With calendar dates, its order could only be opened after midnight, and the UI and API disagreed.

### 12. Money: `numeric(12,2)` / `decimal`, rounded half away from zero to kopecks

- **Why:** exact decimal arithmetic, and the usual commercial rounding. `Money.Round` always returns a scale of 2, so values match what the database returns. The currency is always UAH, so there is no currency field.

### 13. Prices, discount and totals are fixed when they are set, and stored

- **Chosen:**
  - `OrderItem.UnitPrice` is copied from the menu when the line is added (rule 8). Adding the same dish again merges into the existing line, which keeps its price.
  - `DiscountPercent` is decided once, when the order is **opened**, and never recalculated.
  - `Subtotal` and `Total` are stored and recalculated whenever the lines change.
- **Options:**
  - Decide the discount when the order is closed.
  - Compute the totals on every read.
- **Why:** the bill doesn't change under the guest while the order is open, the same idea as the price lock. Stored totals make the reports simple `SUM`s over closed orders.

### 14. The loyalty discount counts only visits completed by closing an order

- **Chosen:** `OrderRules.LoyaltyVisitsOf` counts the customer's Completed reservations at that restaurant **that have an order**. 5 or more such visits give 10%.
- **Options:** the earlier version, which counted every Completed reservation.
- **Why:** the manual `POST /reservations/{id}/complete` needs no order, so it could be used to earn the discount with empty bookings. A Completed reservation with `HasOrder` is exactly one whose order was closed. The seed's window function follows the same definition.

### 15. How a reservation becomes Completed

- **Chosen:** closing its order completes it in the same save. A manual `/complete` is also kept for visits without an order.
- **Options:** a background job that completes reservations once their end time has passed.
- **Why:** fewer moving parts, and the status changes at a real event (the bill being paid), not on a timer.

### 16. Other data-model choices

- **Copied `RestaurantId`:** `Reservation` and `Order` carry their restaurant's id, so lists and reports filter without joins. This is safe because a table never moves to another restaurant.
- **Deletes:** hard delete with `Restrict` foreign keys, so deleting something still referenced returns 409. The alternatives were cascading delete (risky for history) and soft delete (more complexity than needed).
- **Order lines:** one line per dish, enforced by a unique index on `(order_id, menu_item_id)`, which also covers two adds of the same dish at the same moment. `PATCH` changes a line's quantity and `DELETE` removes the line.
- **Statuses:** No-show is allowed from Created or Confirmed, only from the start time on. Cancel is allowed only before the start.
- **Waiters:** only an employee with position Waiter from the same restaurant can serve an order.
- **Duration:** 30 min to 6 h, 2 h by default. Booking is allowed up to exactly 30 days ahead.
- **Database conventions:** snake_case names (EFCore.NamingConventions) and enums stored as strings, so the database is readable and the SQL seed script can rely on the names.
- **Indexes:** chosen to match the queries:
  - `reservations(restaurant_id, starts_at)`, `(table_id, starts_at)`, `(customer_id, restaurant_id, status)`
  - `orders(restaurant_id, closed_at)`, `(waiter_id, closed_at)`
  - `order_items(menu_item_id)`
- **Reports:** only Closed orders count. An order falls in the period of the day it was closed, and every report needs a restaurant.

---

## Seeding and operations

### 17. The seed is a plain SQL script

- **Chosen:** `scripts/seed.sql`, run with `psql`. Every row is generated inside PostgreSQL with `generate_series`, `random()` and `INSERT … SELECT`.
- **Options:**
  - The first plan: a C# console project using Npgsql binary `COPY`.
  - A .NET single-file script with Bogus.
- **Why:** the spec asks for "a script". SQL matches that most directly, needs no extra project, and is the fastest: about 30 seconds for 300,000 reservations and about 1 million order lines.
- **How it stays valid:**
  - Each table has fixed daily slots (12:00, 14:30, 17:00, 19:30, 2 h each), so seeded bookings can never overlap, even with the 15-minute buffer.
  - The discounts come from a window function over earlier visits.
  - `setseed` makes every run produce the same data.
  - It runs in one transaction, and it skips if data already exists.
- **Trade-off:** the data is less varied, and the script is tied by hand to the EF table and column names. Historical rows deliberately skip rule 4 (no past dates).

### 18. Three environments, and migrations as a separate step

- **Chosen:**
  - Development, Staging and Production, each with its own appsettings, database and env file.
  - The base `appsettings.json` has no connection string, so the API refuses to start instead of connecting to the wrong database.
  - Migrations run at startup only in Development. Elsewhere, `--migrate-only` (a one-shot `migrate` service in Compose) applies them and exits.
  - Swagger is off in Production.
- **Options:** migrate at startup everywhere, as the first plan did.
- **Why:** several API instances must not migrate at once, and a production migration should be a reviewed, separate deploy step. An idempotent SQL script can also be generated for review.

### 19. Docker Compose starts everything with one command

- **Chosen:** these services: `db`, `migrate`, `api`, `seed` and `web`.
  - `seed` uses the `postgres:17` image only for its `psql`.
  - `seed` waits on `migrate`, not on the API, so the API image needs no healthcheck (it has no `curl`).
  - Seeding runs only in Development, or with `SEED_DATABASE=true`, and never in Production.

### 20. Tests: domain unit tests plus API tests against real PostgreSQL

- **Chosen:**
  - **Domain tests:** xUnit for every rule, including the boundaries:
    - 14 vs. 15 minutes apart
    - exactly 30 days ahead
    - closing at midnight
    - 4 vs. 5 visits for the discount
    - every status transition
  - **API tests:** the API runs in memory (`WebApplicationFactory`) against a throwaway database on a real PostgreSQL server.
- **Options:**
  - The EF in-memory provider or SQLite.
  - Domain tests only (the first decision).
- **Why:** the important guarantees depend on PostgreSQL itself:
  - the exclusion constraint
  - `xmin` concurrency
  - the unique indexes
  - the error codes they map to

  A fake database can't reproduce any of these. The race tests use a stale `DbContext`, and they fail without the concurrency token.

- **Finding a database:** the tests use the first one available:
  1. `RESERVATIONS_TEST_DB`
  2. the Compose database on `localhost:5432`
  3. a `postgres:17` container started with Testcontainers
- **No database:** the tests skip on a developer machine. They **fail** when `CI=true` or `RESERVATIONS_TEST_REQUIRE_DB=true`, because silent skipping meant a green run could hide that they never ran.
- **CI:** GitHub Actions builds and tests both the API and the web UI on every push to `main` and on every pull request.

---

## Later changes

### 21. A service layer in `Reservations.Application`

- **Chosen:**
  - A fourth project, `Reservations.Application`, between Api and Infrastructure.
  - One service per controller (`OrderService`, `ReservationService`, …): a concrete class with no interface, registered as scoped. It loads what the domain needs, calls the domain method, saves, and maps the result to a response record.
  - The request/response records moved there too (`Reservations.Application.Contracts`).
  - Each controller action is now one call to a service. Routes, status codes, `CreatedAtRoute`/`NoContent` and the Swagger docs stay in the controller.
  - Business rules stay on the entities (decision 4), and errors are still exceptions turned into ProblemDetails (decision 6).
- **Options:**
  - Keep `AppDbContext` in the controllers.
  - MediatR, with one handler per request.
  - Repositories over `AppDbContext`.
- **Why:** `OrdersController` and `ReservationsController` had grown to around 300 lines of queries, concurrency handling and mapping, mixed in with HTTP attributes and docs. Now the controller shows the HTTP contract and the service shows the data access. Services have no ASP.NET types, so other code can call them without HTTP. MediatR adds a layer of indirection that this size doesn't need. Repositories would hide the EF features the code relies on (`xmin` checks, `Include`, projections to response records).
- **Trade-off:** one more project to keep in step: the Dockerfile, the `.sln` and Swagger's XML comments all need it. The services still use EF directly, so they are tested through the API tests against PostgreSQL, not with mocks. The HTTP contract didn't change, with one exception: a Swagger description that had shown the old namespace (`Reservations.Api.Contracts…Date`) now says `Date`.

# Unfamiliar Concept

Vite - Starts a dev server with instant reload - like dotnet build/run

React Router - Maps URLs like /reservations/5 to page components

TanStack Query - Fetches, caches and refreshes data from the API

openapi-fetch + openapi-typescript - Type-safe HTTP calls generated from API

Mantine - Ready-made buttons, inputs, modals, date pickers and toasts

dayjs - Date math, with every time handled

Vitest - Unit and component tests with a API - like xUnit
