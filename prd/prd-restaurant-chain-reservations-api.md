# PRD: Restaurant Chain Reservations API

## Problem Statement

A restaurant chain runs its tables, bookings, guest orders and reporting by hand, or with tools that don't share data. Staff can't reliably tell which tables are free for a given time and party size. Bookings get double-booked or squeezed together with no time to clean the table. Orders aren't tied to the visit they belong to. Menu price changes can silently change bills that are already open. Loyal guests don't get their discount consistently. The owner has no quick way to see revenue for a period, how well each waiter is doing, or which dishes sell best.

The chain needs one backend that:
- holds the master data for restaurants, tables, customers, staff and menus
- enforces the booking and ordering rules every time
- gives the owner the reports they need

It must be easy to stand up, with test data already loaded at realistic volumes.

## Solution

A REST Web API, documented with Swagger, that:

- **Master data:** lets staff create, read, update and delete restaurants, tables, customers, employees, menu items, reservations and orders.
- **Availability search:** finds tables in a restaurant that are free for a given date, time, duration and party size. It respects opening hours, seat counts and a 15-minute cleaning buffer between bookings.
- **Reservation lifecycle:** create → confirm → complete, or cancel (only before the start), or no-show (only after the start). The API enforces all the timing and capacity rules.
- **Order lifecycle:** a waiter opens an order for a confirmed reservation on the day of the visit, adds, changes and removes dishes, and closes the order.
  - The price of each dish is locked when it is added.
  - The loyalty discount is decided when the order is created.
  - A closed order can't be changed.
  - Closing the order completes the reservation.
- **Reservation list:** paged, filterable by restaurant, date and status. Each row shows the customer's name and the table number.
- **Owner reports:** revenue for a period, average check per waiter, and the top 10 dishes in a month.
- **One-command startup:** `docker compose up --build` starts PostgreSQL and the API, applies the schema, and loads a large test dataset with a plain SQL seed script.

## User Stories

### Restaurants, tables, staff, menu (master data)
1. As an owner, I want to create a restaurant with a name, address and opening hours, so that it can take reservations.
2. As an owner, I want to set opening hours that run past midnight (e.g. 18:00–02:00), so that late-night venues are modelled correctly.
3. As an owner, I want to update a restaurant's name, address or opening hours, so that the data stays current.
4. As an owner, I want to list and view restaurants, so that I can see the whole chain.
5. As an owner, I want to delete a restaurant that has no dependent data, so that I can remove mistakes, and get a clear conflict error if it still has tables, staff or history.
6. As a manager, I want to add tables to my restaurant with a number and a seat count, so that guests can book them.
7. As a manager, I want table numbers to be unique within a restaurant, so that staff never confuse two tables.
8. As a manager, I want to change a table's seat count, so that the data matches the real floor layout.
9. As a manager, I want to list a restaurant's tables, so that I can review the floor layout.
10. As a manager, I want to delete a table that has never been booked, and get a conflict error if it has reservations.
11. As a manager, I want to register employees with a name, restaurant and position (waiter or manager), so that orders can be assigned to waiters.
12. As a manager, I want to update or remove employees, and get a conflict error if a waiter has orders on record.
13. As a manager, I want to add menu items with a name, category, price in UAH (two decimals) and availability, so that waiters can add them to orders.
14. As a manager, I want to change a dish's price, so that the menu reflects current pricing, without changing orders that already contain the dish.
15. As a manager, I want to mark a dish as unavailable, so that waiters can't add it to orders while it's off.
16. As a manager, I want to list a restaurant's menu, so that I can review it.
17. As a manager, I want deleting a dish that appears in past orders to be refused, so that order history stays intact. I'll mark it unavailable instead.

### Customers
18. As a host, I want to register a customer with a name and phone number, so that I can book a table for them.
19. As a host, I want phone numbers to be unique, so that one guest doesn't end up as two customer records.
20. As a host, I want to update a customer's name or phone, so that contact details stay correct.
21. As a host, I want to view and list customers, so that I can find returning guests.
22. As a host, I want deleting a customer who has reservations to be refused, so that history and loyalty counts are not lost.

### Availability and reservations
23. As a host, I want to search a restaurant for tables free at a given date, time, duration and party size, so that I can offer the guest a table quickly.
24. As a host, I want the search to return only tables with enough seats for the party, so that I don't offer a table that's too small.
25. As a host, I want the search to return nothing when the requested slot falls outside opening hours, so that I don't offer an impossible booking.
26. As a host, I want the search to leave out tables whose active bookings are within 15 minutes of the requested slot, so that there is always time to clean.
27. As a host, I want to create a reservation for a customer, table, start time, duration and guest count. It starts in the "created" status.
28. As a host, I want the duration to default to 2 hours and be limited to 30 minutes–6 hours, so that bookings are realistic.
29. As a host, I want a reservation that doesn't fit entirely inside opening hours to be rejected with a clear reason.
30. As a host, I want a reservation with more guests than the table has seats to be rejected.
31. As a host, I want a reservation that overlaps another active booking on the same table, or falls within 15 minutes of it, to be rejected.
32. As a host, I want reservations in the past, or more than 30 days ahead, to be rejected.
33. As a host, I want two people booking the same table at the same moment to never both succeed, so that double-bookings are impossible even under concurrent requests.
34. As a host, I want to confirm a created reservation, so that the guest's visit is secured.
35. As a host, I want to cancel a created or confirmed reservation before it starts, so that the table becomes free again.
36. As a host, I want cancelling after the start time to be refused, so that late changes are recorded as no-shows instead.
37. As a host, I want to mark a created or confirmed reservation as "no-show" once its start time has passed, so that missed visits are recorded.
38. As a host, I want marking a no-show before the start time to be refused.
39. As a host, I want to mark a reservation completed by hand when a guest visited without an order.
40. As a host, I want any status change that isn't allowed (e.g. confirming a cancelled reservation) to be rejected with a clear reason.
41. As a host, I want cancelled and no-show reservations to stop blocking the table, so that the slot can be booked again.
42. As a host, I want to edit a reservation's time, duration, table or guest count, with all rules checked again (ignoring the reservation's own current slot), so that I can accommodate changes.
43. As a host, I want to view a single reservation with its status.
44. As a manager, I want to list reservations filtered by restaurant, date and status, with pagination and a total count, so that I can plan the day's service.
45. As a manager, I want each row in the reservation list to show the customer's name and the table number, so that I don't need extra lookups.
46. As a manager, I want the reservation list to respond quickly even with hundreds of thousands of reservations, so that it's usable during service.

### Orders
47. As a waiter, I want to open an order for a confirmed reservation on the day of the visit, so that I can record what the guests eat.
48. As a waiter, I want opening an order for a reservation that isn't confirmed, or on a different day, to be refused.
49. As a waiter, I want each reservation to have at most one order, so that bills aren't split by accident.
50. As a manager, I want only a waiter from the same restaurant to be assigned to an order, so that the waiter reports are accurate.
51. As a waiter, I want to add a dish with a quantity to an open order, so that the bill matches what was served.
52. As a waiter, I want adding a dish that is unavailable, or from another restaurant's menu, to be refused.
53. As a waiter, I want a dish's price to be locked when I add it, so that a later menu price change doesn't change the guest's bill.
54. As a waiter, I want adding a dish already in the order to increase its quantity on the existing line, at the price locked when the line was first added.
55. As a waiter, I want to change the quantity of a line in an open order.
56. As a waiter, I want to remove a line from an open order.
57. As a waiter, I want to see the order's lines, subtotal, discount and total in UAH with kopecks.
58. As a returning guest with 5 or more completed reservations at this restaurant, I want a 10% discount on my order, so that my loyalty is rewarded.
59. As a waiter, I want the discount to be decided once, when the order is created, so that the bill doesn't change unexpectedly while the order is open.
60. As a waiter, I want to close an order, so that the bill is final.
61. As a waiter, I want closing an order to mark its reservation completed, so that I don't have to do it in a second step.
62. As a manager, I want any change to a closed order (adding, removing or editing dishes, editing the order, deleting it) to be refused.
63. As a waiter, I want two edits to the same order at the same moment to never overwrite each other silently. The second one gets a conflict error.
64. As a waiter, I want money amounts rounded to kopecks consistently, so that totals always add up.

### Reports
65. As an owner, I want a restaurant's revenue for a date range, based on closed orders after discounts, so that I can track income.
66. As an owner, I want the average check, order count and name of each waiter in a restaurant for a date range, so that I can compare staff performance.
67. As an owner, I want a restaurant's top 10 dishes by quantity sold in a given month, so that I can tune the menu.
68. As an owner, I want the reports to use the date an order was closed, so that revenue falls in the period when the money was taken.
69. As an owner, I want the reports to respond quickly on a year of data, so that I can use them interactively.

### Operations and developer experience
70. As a developer, I want to start the whole system with one `docker compose up --build`, so that setup takes no manual steps.
71. As a developer, I want the database schema applied automatically when the API starts.
72. As a developer, I want the database seeded automatically with 20 restaurants, 500 tables, 50,000 customers and 300,000 reservations, with an order for every completed reservation, so that I can exercise the API and reports at realistic volume.
73. As a developer, I want the seed to be a plain SQL script that I can also run by hand with psql.
74. As a developer, I want the seed to skip when data already exists, to be all-or-nothing, and to produce the same data on every run.
75. As a developer, I want the seeded data to obey the business rules (no overlaps, consistent totals, correct discounts), so that the reports are meaningful.
76. As a developer, I want Swagger UI with documented endpoints, so that I can explore and test the API in a browser.
77. As an API client, I want errors returned as ProblemDetails with consistent status codes (400 validation, 404 not found, 409 conflict, 422 business rule), so that I can handle them programmatically.
78. As a developer, I want unit tests covering every business rule, including the boundary cases, so that regressions are caught without a database.

## Implementation Decisions

### Stack
- .NET 10 (LTS) and ASP.NET Core Web API with **controllers**.
- EF Core 10 with Npgsql, on PostgreSQL 17.
- Swashbuckle Swagger UI, documented with XML comments.
- xUnit tests.

### Solution structure (three projects plus tests)
- **Domain**
  - Contains entities, enums, business rules and the domain exception types.
  - Has no EF or ASP.NET dependencies.
  - Every business rule lives here as a method on an entity or as a pure rule function, so it can be unit-tested in isolation.
- **Infrastructure**
  - Contains the DbContext, Fluent entity configurations, migrations and the query services for the reservation list and the reports.
- **Api**
  - Contains controllers, request/response DTOs (records), input validation, exception-to-ProblemDetails mapping, Swagger, and startup that applies migrations.
- **Domain tests**
  - xUnit tests of every rule, using a fake `TimeProvider`.

### Time model
- All restaurants run in one time zone (Europe/Kyiv).
- Reservation times are stored as local timestamps without a time zone.
- "Now" always comes from an injected `TimeProvider`, never from the system clock directly.
- Each restaurant has one open/close time pair that applies every day.
  - If the close time is at or before the open time, the restaurant closes after midnight. Rule 1 handles that case.

### Money
- Stored as `numeric(12,2)` and handled as `decimal`.
- Rounded to kopecks with midpoint-away-from-zero rounding.
- Currency is always UAH. No currency field.

### Domain model
- **Restaurant**: name, address, open time, close time.
- **Table**: restaurant, number (unique per restaurant), seats.
- **Customer**: name, phone (unique).
- **Employee**: name, restaurant, position (Waiter | Manager).
- **Reservation**: customer, table, restaurant (denormalized from the table for fast filtering and reports), start, duration, guest count, status (Created | Confirmed | Completed | Cancelled | NoShow). The end time is derived from start and duration.
- **MenuItem**: restaurant, name, category, price, is-available.
- **Order**: reservation (unique, one order per reservation), waiter, status (Open | Closed), discount percent, created-at, closed-at, subtotal, total.
- **OrderItem**: order, menu item, quantity, unit price. The unit price is copied from the menu item when the line is added.

### Business rules (where and how)
1. **Opening hours.** The reservation `[start, start + duration]` must lie entirely inside an opening window. Overnight windows are supported.
2. **Capacity.** Guests must be between 1 and the table's seat count.
3. **No overlap, 15-minute buffer.** A candidate reservation conflicts with an existing one on the same table when each starts before the other's end + 15 minutes. Only Created and Confirmed reservations block the table.
   - The application checks this first.
   - A PostgreSQL exclusion constraint is the concurrency backstop: GiST on the table id and a time range extended by 15 minutes, applied only to active statuses, which needs `btree_gist`.
   - A violation of the constraint maps to 409.
4. **Booking window.** The start must not be in the past and must be at most 30 days after now. Exactly 30 days is allowed.
5. **Status transitions.** Allowed transitions:
   - Confirm: Created → Confirmed, only before the start.
   - Cancel: Created or Confirmed → Cancelled, only before the start.
   - No-show: Created or Confirmed → NoShow, only at or after the start.
   - Complete: Confirmed → Completed. Triggered by closing the order, or by hand through the complete endpoint.
   - Any other transition is rejected.
6. **Order creation.** The reservation must be Confirmed, and today's date must equal the reservation's start date.
   - The waiter must be an employee with position Waiter at the reservation's restaurant.
   - A reservation can have at most one order.
7. **Adding dishes.** The menu item must be available and belong to the reservation's restaurant.
8. **Price lock.** The unit price is copied onto the order line when the line is added.
   - Adding the same dish again increases the quantity on the existing line and keeps its locked price.
   - Changing a quantity keeps the locked price.
9. **Closed orders are immutable.** Every method that changes an order rejects a Closed order. This covers adding, changing and removing lines, editing the order, deleting it, and closing it again.
10. **Loyalty discount.** When an order is created, the customer's Completed reservations at that restaurant are counted. If there are 5 or more, 10% is stored on the order and never recalculated.
    - Subtotal = Σ(unit price × quantity).
    - Total = subtotal × (1 − discount), rounded to kopecks.
- A broken rule throws a business-rule exception, which maps to 422. A missing referenced entity maps to 404.

### Persistence
- Snake_case naming; enums stored as strings.
- Foreign keys use Restrict on delete. Deleting a referenced entity returns 409 rather than cascading.
- Indexes:
  - reservations: (restaurant, start), (table, start), (customer, restaurant, status)
  - orders: waiter, closed-at
  - order items: menu item
- Optimistic concurrency on Order using Postgres `xmin`. A conflicting concurrent edit returns 409.
- The API applies migrations at startup.

### API contract (resource shape)
- **Restaurants:** full CRUD at the top level.
- **Tables and menu items:** CRUD nested under a restaurant.
- **Customers and employees:** CRUD at the top level.
- **Available tables:** a query on a restaurant with date, time, duration (optional, default 2 h) and guests. Returns the matching tables.
- **Reservations:**
  - CRUD. Update checks all rules again, ignoring the reservation's own current slot.
  - Action endpoints: confirm, cancel, no-show, complete.
  - The list takes optional restaurant, date and status filters plus page and pageSize. It returns the items and a total count.
  - Each list item includes the customer name and table number, read with a no-tracking projection.
- **Orders:**
  - Create under a reservation, with the waiter id in the body.
  - Get by id.
  - Lines: add (menu item and quantity), change quantity (PATCH), remove.
  - A close action.
  - Update and delete are guarded by rule 9.
- **Reports** (restaurant id required; only Closed orders count; the period is based on closed-at):
  - Revenue for a from/to range: the sum of order totals.
  - Average check by waiter for a from/to range: waiter id, name, order count, average total.
  - Top dishes for a year/month: the 10 menu items with the highest total quantity, with name and quantity.
- **Errors:** ProblemDetails from a global exception handler.
  - 400: input validation.
  - 404: not found.
  - 409: unique, foreign-key, exclusion or concurrency conflicts.
  - 422: business rules.
- **Duration:** validated to 30 min–6 h; defaults to 2 h when left out.

### Seed script
- A plain PostgreSQL script, run with psql. Every row is generated inside the database with `generate_series`, `random()` and `INSERT … SELECT`.
- **Idempotent:** it skips if restaurants already exist.
- **Atomic:** it runs in a single transaction.
- **Deterministic:** it fixes the random seed at the start.
- **Data volumes:**
  - 20 restaurants, each open at least 10:00–23:00.
  - 500 tables: 25 per restaurant, 2–8 seats.
  - 12 employees per restaurant: 10 waiters and 2 managers.
  - 40 menu items per restaurant across categories, priced 50–900 UAH, about 10% unavailable.
  - 50,000 customers with unique phone numbers.
- **Reservations:** exactly 300,000, taken at random from fixed daily slots per table (12:00, 14:30, 17:00, 19:30, 2 h each), so seeded bookings can never overlap even with the 15-minute buffer. They cover roughly the past year to 30 days ahead.
  - Past reservations: about 85% Completed, 10% Cancelled, 5% No-show.
  - Today and future reservations: Created or Confirmed.
- **Orders:** every Completed reservation gets one Closed order with 2–6 dishes in quantities of 1–3. Locked prices are copied from the menu.
  - The discount comes from a window-function running count of the customer's earlier completed visits at that restaurant.
  - Totals are computed and rounded in SQL.
- The script runs ANALYZE at the end and prints the row counts.
- Historical rows deliberately skip rule 4, because they are data, not API calls.

### Docker
- The compose file has three services:
  - **db:** postgres:17 with a healthcheck and a named volume.
  - **api:** a multi-stage build, port 8080. It waits for a healthy db and migrates at startup.
  - **seed:** uses a postgres image for its psql client. A wrapper waits until the schema exists, runs the script, then exits.
- Everything starts with one command, and Swagger is then available on the API port.

## Testing Decisions

- **What makes a good test here:**
  - Tests check observable behaviour of the domain (allowed or rejected, the resulting status, the resulting amounts), not implementation details.
  - Each rule has tests on both sides of its boundary.
  - Time is controlled with a fake clock, so no test depends on when it runs.
- **Scope:** unit tests only, against the Domain project. There are no integration tests or Testcontainers.
  - The database-level guarantees (the exclusion constraint, report SQL, list performance) are checked by hand, following the Verification steps in PLAN.md.
- **Modules tested:** the Reservation entity and its rule functions, and the Order entity.
- **Cases per rule:**
  - **Rule 1:** inside hours; starting exactly at open; ending exactly at close; spilling over close; starting before open; overnight-closing restaurant, both inside and spilling over.
  - **Rule 2:** guests equal to seats is accepted; seats + 1 is rejected; zero guests is rejected.
  - **Rule 3:** 14-minute gap conflicts; 15-minute gap is OK; full overlap conflicts; Cancelled and NoShow don't block; a different table never conflicts; the reservation's own slot is ignored when it is updated.
  - **Rule 4:** past is rejected; now + 30 days is accepted; now + 30 days + 1 minute is rejected.
  - **Rule 5:** every allowed and forbidden transition; cancel just before vs. just after the start; no-show just before vs. just after the start; no-show from Created.
  - **Rule 6:** a non-confirmed reservation is rejected; the previous day and the next day are rejected; the same day is accepted; a non-waiter or a waiter from another restaurant is rejected.
  - **Rule 7:** an unavailable dish is rejected; a dish from another restaurant is rejected.
  - **Rule 8:** the menu price changes after the dish is added and the total doesn't change; adding the same dish again keeps the original locked price.
  - **Rule 9:** every mutating method fails on a Closed order.
  - **Rule 10:** 4 completed reservations gives no discount; 5 gives 10%; completed reservations at another restaurant don't count; rounding to kopecks at the midpoint.

## Out of Scope

- Payments, payment methods, tips and fiscal receipts.
- Authentication, authorization and per-role access control. Positions are data only and are not enforced as permissions.
- Multiple time zones, and opening hours that differ by weekday, holidays or special closures.
- Joining tables together for large parties, or seating plans.
- Notifications (SMS or email confirmations and reminders).
- Background jobs that change reservation statuses automatically.
- Soft delete and audit trails.
- Integration, load and end-to-end automated tests.
- A frontend UI. Swagger is the only interface.

## Further Notes

These defaults were chosen without asking, to fill small gaps in the spec. They are easy to revisit:
- Confirmation is allowed only before the start.
- An order with no lines can't be closed (422).
- Changing a quantity to zero or less is rejected; the client removes the line instead.
- Editing a reservation is allowed only while it is Created or Confirmed and before it starts.
- Deleting a reservation is allowed only if it has no order.

Other notes:
- The paged reservation list should respond in roughly 200 ms or less on the seeded data. The indexes above are designed for this.
- The seed script is coupled to the schema produced by EF migrations (snake_case names). If an entity changes, the script must be updated with it.
- PLAN.md in the repo root holds the matching implementation plan and verification checklist. It should be kept consistent with this PRD.
