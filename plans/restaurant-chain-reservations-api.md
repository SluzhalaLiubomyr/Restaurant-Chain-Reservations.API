# Plan: Restaurant Chain Reservations API

> Source PRD: `plans/prd-restaurant-chain-reservations-api.md` (the detailed design reference is `PLAN.md` in the repo root)

## Architectural decisions

Durable decisions that apply across all phases:

- **Stack**: .NET 10, ASP.NET Core Web API with controllers, EF Core 10 + Npgsql, PostgreSQL 17, Swashbuckle Swagger UI with XML comments, xUnit.
- **Solution shape**: Domain (entities, rules, domain exceptions; no EF or ASP.NET dependencies), Infrastructure (DbContext, Fluent configurations, migrations, read-side query services), Api (controllers, record DTOs, validation, ProblemDetails, startup), Domain tests.
- **Routes**:
  - `/restaurants`, `/restaurants/{id}/tables`, `/restaurants/{id}/menu-items`, `/customers`, `/employees`: CRUD
  - `GET /restaurants/{id}/available-tables?date=&time=&duration=&guests=`
  - `/reservations`: CRUD, and `GET /reservations?restaurantId=&date=&status=&page=&pageSize=` for the list
  - `POST /reservations/{id}/confirm | /cancel | /no-show | /complete`
  - `POST /reservations/{id}/order` (body: `waiterId`), `GET | PUT | DELETE /orders/{id}`
  - `POST /orders/{id}/items`, `PATCH /orders/{id}/items/{itemId}`, `DELETE /orders/{id}/items/{itemId}`, `POST /orders/{id}/close`
  - `GET /reports/revenue?restaurantId=&from=&to=`, `GET /reports/average-check-by-waiter?restaurantId=&from=&to=`, `GET /reports/top-dishes?restaurantId=&year=&month=`
- **Key models**: Restaurant, Table, Customer, Employee (Waiter | Manager), MenuItem, Reservation (Created | Confirmed | Completed | Cancelled | NoShow; keeps a denormalized restaurant id), Order (Open | Closed; one per reservation), OrderItem (copies the unit price when added).
- **Schema**: snake_case names, enums stored as strings, every foreign key set to Restrict on delete, money as `numeric(12,2)`, reservation times as `timestamp without time zone` in Europe/Kyiv local time.
- **Time**: "now" always comes from an injected `TimeProvider`. Each restaurant has one open/close pair that applies every day; when close ≤ open, the restaurant closes after midnight.
- **Money**: `decimal`, rounded to kopecks with midpoint away from zero, always UAH.
- **Errors**: ProblemDetails from a global exception handler: 400 validation, 404 not found, 409 unique, foreign-key, exclusion or concurrency conflict, 422 business rule.
- **Auth**: none (out of scope).
- **Runtime**: `docker compose up --build` starts the `db`, `api` (port 8080, migrates at startup) and `seed` services.

---

## Phase 1: Walking skeleton + Restaurants CRUD

**User stories**: 1, 2, 3, 4, 5, 70, 71, 76, 77

### What to build

The smallest end-to-end system. The solution, its projects and the test project exist. `docker compose up --build` starts PostgreSQL and the API, the API applies migrations at startup, and Swagger is served on port 8080. Restaurant CRUD goes through every layer: a domain entity with opening hours (overnight closing supported), the migration, a controller with validated DTOs, and the global ProblemDetails handler with its status-code mapping in place.

### Acceptance criteria

- [x] `docker compose up --build` on a clean machine starts `db` and `api` with no manual steps, and Swagger UI loads at `http://localhost:8080/swagger`
- [x] The schema is created automatically on first start
- [x] Restaurants can be created, listed, read, updated and deleted through Swagger
- [x] Opening hours such as 18:00–02:00 are accepted and stored
- [x] Invalid input returns 400 ProblemDetails, an unknown id returns 404
- [x] Deleting a restaurant that has dependent rows returns 409 (checked once tables exist in phase 2)
- [x] `dotnet test` runs, with at least one domain test passing

---

## Phase 2: Remaining master data (tables, customers, employees, menu items)

**User stories**: 6–22

### What to build

CRUD for the rest of the master data, using the patterns from phase 1. Tables and menu items are nested under a restaurant. Customers and employees are top-level. Uniqueness rules are enforced in the database and surface as 409. Deletes that would orphan history are refused with 409 because of the Restrict foreign keys. Prices are stored and returned with two decimals, and a dish can be marked unavailable.

### Acceptance criteria

- [x] Tables: CRUD under `/restaurants/{id}/tables`, a duplicate number in the same restaurant returns 409, the same number in another restaurant is allowed, the seat count can be changed
- [x] Customers: CRUD, a duplicate phone returns 409
- [x] Employees: CRUD with a position of Waiter or Manager and a restaurant
- [x] Menu items: CRUD under `/restaurants/{id}/menu-items`, the price is stored as `numeric(12,2)`, availability can be toggled
- [x] A reference to a non-existent restaurant returns 404
- [x] Deleting a restaurant that has tables now returns 409
- [x] The 409 delete guards for tables with reservations, customers with reservations, waiters with orders and dishes in orders are wired through the foreign keys, and are checked again once those rows exist

---

## Phase 3: Create and view a reservation (rules 1, 2, 4)

**User stories**: 27, 28, 29, 30, 32, 43

### What to build

`POST /reservations` creates a reservation in the Created status for a customer, table, start time, duration and guest count. The duration defaults to 2 h and must be 30 min–6 h. The domain checks that the whole reservation fits inside opening hours (including overnight windows), that the guest count is between 1 and the table's seat count, and that the start is not in the past and at most 30 days ahead. The restaurant id is copied from the table. `GET /reservations/{id}` returns the reservation with its status.

### Acceptance criteria

- [x] A valid reservation is created with status Created, and the duration defaults to 2 h when left out
- [x] A duration outside 30 min–6 h returns 400
- [x] Rule violations return 422 with a clear reason
- [x] An unknown customer or table returns 404
- [x] Unit tests for rule 1: inside hours, starting exactly at open, ending exactly at close, spilling over close, starting before open, overnight inside, overnight spilling over
- [x] Unit tests for rule 2: guests = seats accepted, seats + 1 rejected, 0 rejected
- [x] Unit tests for rule 4: past rejected, now + 30 days accepted, now + 30 days + 1 minute rejected, all with a fake clock

---

## Phase 4: No overlap with a 15-minute buffer (rule 3) + concurrency backstop

**User stories**: 31, 33

### What to build

Creating a reservation also checks the table's active (Created or Confirmed) reservations. A candidate conflicts when each starts before the other's end plus 15 minutes. A migration enables `btree_gist` and adds an exclusion constraint on the table id and the time range extended by 15 minutes, applied only to active statuses. A violation of the constraint maps to 409, so concurrent double-bookings can never both succeed.

### Acceptance criteria

- [x] A booking that overlaps, or falls within 15 minutes of, an active booking on the same table returns 422
- [x] Two simultaneous requests for the same slot result in exactly one success and one 409 (or 422), checked by hand
- [x] The exclusion constraint exists in the database and ignores Cancelled and NoShow rows
- [x] Unit tests: a 14-minute gap conflicts, a 15-minute gap is OK, full overlap conflicts, Cancelled and NoShow don't block, a different table never conflicts

---

## Phase 5: Reservation lifecycle — transitions, edit and delete (rule 5)

**User stories**: 34–42

### What to build

Action endpoints for confirm, cancel, no-show and complete. The domain enforces the allowed transitions and their timing: confirm and cancel only before the start, no-show only at or after the start, complete only from Confirmed. Every other transition returns 422. `PUT /reservations/{id}` lets the time, duration, table or guest count change while the reservation is Created or Confirmed and has not started, re-checking rules 1–4 while ignoring the reservation's own current slot. `DELETE` is allowed only when the reservation has no order.

### Acceptance criteria

- [x] Each action endpoint performs its allowed transition and returns the new status
- [x] Forbidden transitions (e.g. confirming a cancelled reservation) return 422 with a reason
- [x] After a cancel or a no-show, the same slot can be booked again
- [x] An edit that moves a reservation slightly within its own slot succeeds, and an edit into another booking's buffer returns 422
- [x] Editing a reservation after its start, or one that is not Created or Confirmed, returns 422
- [x] Unit tests: every allowed and forbidden transition, cancel just before vs. just after the start, no-show just before vs. just after the start, no-show from Created, the own slot ignored on update

---

## Phase 6: Availability search

**User stories**: 23, 24, 25, 26

### What to build

`GET /restaurants/{id}/available-tables` takes a date, time, optional duration (default 2 h) and guest count, and returns the restaurant's tables that have enough seats and no conflicting active reservation, using the same domain rules as booking. If the requested slot falls outside opening hours, the result is empty.

### Acceptance criteria

- [x] Only tables with seats ≥ guests are returned
- [x] A slot outside opening hours (including the overnight case) returns an empty list
- [x] A table with an active booking within 15 minutes of the slot is left out, and a table whose booking was cancelled is included
- [x] Every table the search returns can actually be booked for that slot
- [x] An unknown restaurant returns 404, and invalid parameters return 400

---

## Phase 7: Paged reservation list

**User stories**: 44, 45, 46

### What to build

`GET /reservations` with optional restaurant, date and status filters, plus page and pageSize. The response holds the items and a total count. Each row includes the customer's name and the table number, read with a no-tracking projection. The reservation indexes on (restaurant, start), (table, start) and (customer, restaurant, status) are added.

### Acceptance criteria

- [x] Each filter works alone and combined with the others, and `totalCount` matches the filter
- [x] Each row shows `customerName` and `tableNumber`
- [x] pageSize is limited to a sensible maximum, and invalid paging returns 400
- [x] The indexes exist in the migration
- [x] The response time of roughly 200 ms or less is checked on the seeded data in phase 11

---

## Phase 8: Open an order + loyalty discount (rules 6, 10)

**User stories**: 47, 48, 49, 50, 57, 58, 59

### What to build

`POST /reservations/{id}/order` with a waiter id opens an Open order. The domain requires the reservation to be Confirmed, today (from the `TimeProvider`) to be the reservation's start date, and the waiter to be a Waiter at the reservation's restaurant. Only one order is allowed per reservation. When the order is created, the customer's Completed reservations at that restaurant are counted, and 10% is stored as the discount if there are 5 or more. `GET /orders/{id}` returns the lines, subtotal, discount and total.

### Acceptance criteria

- [x] An order is created for a confirmed reservation on the same day
- [x] A non-confirmed reservation, or a different day, returns 422
- [x] A manager, or a waiter from another restaurant, returns 422
- [x] A second order for the same reservation returns 409 or 422
- [x] A customer with 5 or more completed visits at that restaurant gets 10%, and visits at other restaurants don't count
- [x] Only visits completed by closing an order count; a visit completed by hand (no order) doesn't
- [x] Unit tests: rule 6 (not confirmed, previous day, next day, same day, wrong waiter) and rule 10 (4 gives no discount, 5 gives 10%, another restaurant doesn't count)

---

## Phase 9: Order lines + price lock (rules 7, 8)

**User stories**: 51–57, 64

### What to build

Add a dish with a quantity, change a line's quantity with PATCH, and remove a line. Only available dishes from the reservation's restaurant can be added. The unit price is copied when the line is added. Adding a dish that is already in the order raises the quantity on the existing line at its locked price. Quantities of zero or less are rejected. The subtotal, discount and total are recalculated and rounded to kopecks.

### Acceptance criteria

- [x] Lines can be added, changed and removed, and the order totals update correctly
- [x] An unavailable dish, or a dish from another restaurant, returns 422
- [x] Changing the menu price after a dish is added leaves the order total unchanged
- [x] Adding the same dish again merges it into one line at the original price
- [x] A quantity of 0 or less returns 400 or 422
- [x] Unit tests: rule 7 (unavailable, other restaurant), rule 8 (price change after adding, repeat add keeps the locked price), rounding to kopecks at the midpoint

---

## Phase 10: Close an order + immutability + optimistic concurrency (rule 9)

**User stories**: 60, 61, 62, 63

### What to build

`POST /orders/{id}/close` sets the order to Closed, records closed-at and marks the reservation Completed in the same save. An order with no lines can't be closed. Every mutating operation on a closed order is rejected: adding, changing or removing lines, PUT, DELETE and closing again. Order uses `xmin` for optimistic concurrency, so a conflicting concurrent edit returns 409 instead of silently overwriting. Indexes on orders (waiter, closed-at) and order items (menu item) are added.

### Acceptance criteria

- [x] Closing an order sets Closed and closed-at, and the reservation becomes Completed
- [x] Closing an empty order returns 422
- [x] Every mutation on a closed order returns 422
- [x] Two concurrent edits to the same order give one success and one 409, checked by hand
- [x] The full Swagger flow from PLAN.md's Verification section passes end to end: search, book, confirm, order, add dishes, change the price, close, then a rejected edit
- [x] Unit tests: every mutating method fails on a closed order

---

## Phase 11: Seed script + seed service

**User stories**: 72, 73, 74, 75 (and checking 46)

### What to build

`scripts/seed.sql` is a plain PostgreSQL script that generates every row inside the database: 20 restaurants, 500 tables, 240 employees, 800 menu items, 50,000 customers and exactly 300,000 reservations taken from fixed non-overlapping daily slots. Every Completed reservation gets a Closed order with locked prices, discounts from a window-function count of earlier visits, and totals rounded in SQL. The script is idempotent, runs in one transaction and fixes the random seed. A `seed` compose service waits for the schema, runs the script with psql and exits.

### Acceptance criteria

- [x] `docker compose up --build` from a clean volume ends with the seed printing 20 / 500 / 50,000 / 300,000 and the other row counts
- [x] A second `docker compose up` prints that the seed is skipped, with no duplicate rows
- [x] Two runs on fresh volumes produce identical data
- [x] The script also runs by hand with `psql -f scripts/seed.sql`
- [x] The SQL checks pass: no active overlaps within 15 minutes, exactly one Closed order per Completed reservation, every order total equals its line sum minus the discount
- [x] The filtered, paged reservation list responds in about 200 ms or less on the seeded data

---

## Phase 12: Owner reports

**User stories**: 65, 66, 67, 68, 69

### What to build

Three read-only report endpoints over Closed orders, bucketed by closed-at, implemented as no-tracking queries in Infrastructure: revenue for a restaurant and date range (the sum of order totals after discount), average check per waiter (waiter id, name, order count, average total), and the top 10 dishes by quantity for a year and month (menu item, name, quantity).

### Acceptance criteria

- [x] Revenue matches a hand-written SQL sum over the seeded data for the same range
- [x] Average check per waiter lists every waiter with closed orders in the range, with correct counts and averages rounded to kopecks
- [x] Top dishes returns at most 10 rows, ordered by quantity descending
- [x] Open orders are excluded, and an order counts in the period of its closed-at date
- [x] An unknown restaurant returns 404, and an invalid range or month returns 400
- [x] Each report responds interactively (well under a second) on a year of seeded data
