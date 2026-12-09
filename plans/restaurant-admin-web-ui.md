# Plan: Restaurant Administrator Web UI

> Source PRD: `prd/prd-restaurant-admin-web-ui.md`

## Architectural decisions

Durable decisions that apply across all phases:

- **Stack**: React + TypeScript + Vite, Mantine (core, dates, notifications, modals), TanStack Query for server state, React Router, openapi-typescript + a typed fetch wrapper (e.g. openapi-fetch). Tests use Vitest + React Testing Library + MSW. UI text is in English only.
- **Location**: a new top-level frontend folder in this repository, next to the .NET solution and separate from it.
- **API access**: the browser only calls the relative `/api` base path. The Vite dev server proxies `/api` to the Development API and strips the prefix. In docker-compose, an nginx `web` service serves the static build and proxies `/api` to the `api` service. No CORS is added to the API.
- **UI routes** (the URL is the source of truth):
  - `/`: restaurant picker
  - `/restaurants/:restaurantId/day?date=YYYY-MM-DD&status=&page=&pageSize=`: day view
  - `/restaurants/:restaurantId/reservations/new?date=…`: new reservation (page or modal on the day view)
  - `/reservations/:reservationId`: reservation card (reservation section + order section)
- **API endpoints used** (existing): `GET /restaurants`, `GET /restaurants/{id}`, `GET /reservations` (paged, filtered by restaurant/date/status), `GET|POST|PUT /reservations[/{id}]`, `POST /reservations/{id}/confirm|cancel|no-show`, `GET /restaurants/{id}/available-tables`, `GET /customers` (search), `GET /employees` (waiters of a restaurant), `GET /restaurants/{id}/menu-items`, `POST /reservations/{id}/order`, `GET|PUT /orders/{id}`, `POST /orders/{id}/close`, `POST /orders/{id}/items`, `PATCH|DELETE /orders/{id}/items/{itemId}`.
- **Backend additions** (additive, non-breaking):
  - `GET /reservations/{id}/order` returns `OrderResponse`, or 404. The detail text must tell "reservation not found" apart from "reservation has no order".
  - `ReservationResponse` gains `customerName`, `tableNumber` and a nullable `orderId`.
  - `ReservationListItem` gains a nullable `orderId`.
- **Time**: all wall-clock values are Europe/Kyiv local. `startsAt` is sent without an offset. "Today" is computed in Kyiv, not in the browser's zone. Times are shown in 24-hour format. For overnight restaurants, times after midnight belong to the previous day's opening.
- **Money**: UAH with 2 decimals. Totals, discount and locked prices always come from the server and are never computed on the client.
- **Query keys**: lists are keyed by restaurant, date, status and page. Details are keyed by reservation id and order id. Order mutations write the returned order into the cache. Reservation mutations invalidate the day list and the reservation detail.
- **Error contract**: 400 shows field errors next to their inputs and the rest in a notification. 404 shows a "not found" screen with a link back. 409 shows a notification and reloads the affected data. 422 shows the server's `detail` as is. Network and 5xx errors show a generic notification with retry and the traceId in small print.
- **Out of scope**: auth, CRUD for master data, reports, deleting reservations or orders, manual complete, real-time updates, phone layout, Playwright E2E.

---

## Phase 1: Skeleton (restaurant picker end to end)

**User stories**: 1, 2, 67, 68, 69, 63 (error-wrapper foundation)

### What to build

The thinnest path through every layer: a running frontend that loads the list of restaurants through the `/api` proxy, both in the Vite dev server and in docker-compose. This phase sets up the project tooling, Mantine providers, the router, the query client, the type-generation script against the Development API's swagger.json (with the generated file committed), and the typed fetch wrapper that turns ProblemDetails into a typed error (status, title, detail, field errors, traceId). The root route lists the restaurants with name and address, and each one links to its day view (a placeholder for now). docker-compose gains a `web` service: a multi-stage Node build served by nginx, which proxies `/api` to `api`. Its port is configurable like `API_PORT` and it works with the existing env-file pattern.

### Acceptance criteria

- [x] One command starts the dev server, and the restaurant list loads from the local API with no CORS configuration.
- [x] `docker compose up --build` brings up `web` alongside `api`, and the restaurant list loads through nginx at the configured web port.
- [x] Types are generated from swagger.json by a script, the output is committed, and changing the contract breaks the TypeScript build.
- [x] The fetch wrapper parses ProblemDetails into a typed error. A unit test covers 400 (field errors), 404, 409, 422 and a network failure.
- [x] The restaurant picker shows a loading state, an error state with retry, and a list of name + address.
- [x] The Vitest + RTL + MSW harness runs, with one flow test for the restaurant picker.

---

## Phase 2: Day view (pick a day, see its reservations)

**User stories**: 3, 4, 5, 6, 7, 8, 9, 10, 14, 15, 64, 66

### What to build

Selecting a restaurant opens the day view. The restaurant and date live in the URL. The date defaults to today in Kyiv. Prev/next buttons and a calendar change the day. The header shows the restaurant's opening hours, marking "closes after midnight" where it applies. The list shows that day's reservations ordered by start time: start–end, table number, customer name, guests, duration, and a colour-coded status badge. It has clear loading, empty and error/retry states. This phase introduces the time module (Kyiv today, date and HH:mm formatting) with unit tests.

### Acceptance criteria

- [x] Reloading, the back button and a shared link restore the same restaurant and day.
- [x] Without a date in the URL, the view opens on today in Europe/Kyiv, whatever the browser's zone (tested).
- [x] Prev/next and the calendar update the URL and the list.
- [x] Opening hours are shown, including the overnight marker.
- [x] Rows are ordered by start time and show every listed field. Badges are distinct for Created, Confirmed, Completed, Cancelled and NoShow.
- [x] Empty and error states are tested, and retry refetches.
- [ ] The layout works on a desktop and remains usable at tablet width.

---

## Phase 3: Day view status filter and paging

**User stories**: 11, 12

### What to build

Add a status filter and paging to the day view. Status, page and page size are kept in the URL. The page size defaults to 20 and can be set up to 100. The total count is shown. Changing the filter resets to page 1.

### Acceptance criteria

- [x] Filtering by status requests only that status and updates the URL.
- [x] The pager shows the total count and navigates between pages. Page size can be chosen up to 100.
- [x] Changing the filter or the day resets the page to 1.
- [x] A flow test covers load → filter → page against MSW.

---

## Phase 4: Read-only reservation card, with backend detail fields

**User stories**: 13, 33, 41, 42, 43 (indicator), 63 (404)

### What to build

Backend: `ReservationResponse` gains `customerName`, `tableNumber` and a nullable `orderId`, and `ReservationListItem` gains a nullable `orderId`. Both are covered by tests in the existing style. Regenerate the frontend types. Clicking a day-view row opens `/reservations/:reservationId`, which shows the restaurant, table number, customer name, start and end, duration, guests and status. It shows whether an order exists and links back to the day view for this reservation's restaurant and date. Final statuses are shown as read-only. An unknown id shows a "not found" screen with a link back.

### Acceptance criteria

- [x] The API returns the new fields on the detail and list endpoints. Existing clients are unaffected, and backend tests pass.
- [x] The regenerated types are committed.
- [x] Clicking a row navigates to the card, and the card shows every listed field.
- [x] A "has order" indicator reflects `orderId`.
- [x] The back link returns to the correct restaurant and date.
- [x] A 404 shows a not-found screen with a link back.

---

## Phase 5: Reservation status actions

**User stories**: 34, 35, 36, 37, 38, 62, 63

### What to build

Introduce the rules module: pure functions that mirror the domain gating from status, start time, Kyiv "now" and whether an order exists. Each rule gets exhaustive unit tests. The card shows only the allowed actions: Confirm (Created, before start), Cancel (Created/Confirmed, before start, no order) and No-show (Created/Confirmed, at or after start, no order). Cancel and No-show ask for confirmation first. While a request is in flight, buttons are disabled and show a loader. On success, the day list and reservation detail are invalidated. 422 detail and 409 reload are handled through the shared error contract.

### Acceptance criteria

- [x] The rules module has unit tests for each status × time × order combination, including the exact start-time boundary.
- [x] Only allowed actions are rendered. Final statuses show no actions.
- [x] Cancel and No-show require a confirmation dialog.
- [x] A double submit is impossible while a request is in flight.
- [x] A 422 shows the server detail as is. A 409 notifies and reloads the reservation.
- [x] A flow test covers confirm, cancel and no-show against MSW.

---

## Phase 6: Available-table search

**User stories**: 16, 17, 18, 19, 20, 21, 22, 23, 24, 25

### What to build

A "New reservation" button on the day view opens the new-reservation flow, pre-filled with the restaurant and day. Its first step searches for free tables. The date picker allows only today through today + 30 days (Kyiv). The start-time picker offers 15-minute steps inside opening hours; for overnight restaurants it continues past midnight, and those times belong to the selected day's opening. Duration has presets (1h, 1.5h, 2h, 3h) and a custom value from 30 to 360 minutes, defaulting to 120. Results list the free tables with number and seats, ordered by number. When nothing is free, a message explains the likely reasons. Changing any input clears the results.

### Acceptance criteria

- [ ] The time module's unit tests cover slot generation for normal and overnight hours, `startsAt` building without an offset, and the 30-day window edges.
- [ ] Dates outside the bookable window are disabled.
- [ ] Only valid 15-minute slots are offered.
- [ ] Results are ordered by table number and show seats.
- [ ] The empty result shows the explanatory message.
- [ ] Changing any input clears previous results (tested).

---

## Phase 7: Book a reservation

**User stories**: 26, 27, 28, 29, 30, 31, 32

### What to build

Complete the new-reservation flow: pick a table from the search results, then pick an existing customer through a debounced search-as-you-type picker (name contains / phone prefix, first page, name + phone shown). If no customer matches, the admin is told the customer must exist first. The guest count is capped at the chosen table's seats. A summary step shows restaurant, table, date, time, duration, guests and customer before confirming. Success navigates to the new card with a notification. A 409 ("table was just taken") notifies the admin, refreshes availability and keeps the other inputs. A 422 shows the server detail, and 400 field errors appear next to their inputs.

### Acceptance criteria

- [ ] Customer search is debounced and shows name + phone, with a "must exist first" empty state.
- [ ] The guest input cannot exceed the chosen table's seats.
- [ ] The summary shows every listed field before submitting.
- [ ] Success lands on the reservation card with a success notification, and the day list is invalidated.
- [ ] A flow test covers search → pick → customer → book, including the 409 path that refreshes availability without losing inputs.
- [ ] 422 and 400 errors are displayed per the error contract.

---

## Phase 8: Edit a reservation

**User stories**: 39, 40

### What to build

While the rules allow editing, the card offers an Edit action. It opens a form for table, start time, duration and guests, which reuses the available-table search so the booking can only move to a free table. Saving invalidates the detail and the day list. 409 and 422 errors are handled as in booking.

### Acceptance criteria

- [ ] Edit is shown only when the rules module allows it (unit-tested).
- [ ] The form is pre-filled from the reservation and reuses the table search and time pickers.
- [ ] A successful save updates the card and the day list.
- [ ] A 409 refreshes availability, and a 422 shows the server detail.

---

## Phase 9: Open an order, with backend endpoint

**User stories**: 43, 44, 45, 46, 47, 55

### What to build

Backend: add `GET /reservations/{id}/order`, which returns the order in the existing `OrderResponse` shape. It returns 404 when the reservation does not exist and 404 when the reservation has no order yet, with different detail text for each. Tests follow the existing style. Regenerate the types. The card's order section loads the order when `orderId` is set. Without an order, "Open order" is available only for a Confirmed reservation on its own Kyiv day; otherwise it is disabled and shows the reason. Opening asks for a waiter from a picker that lists only this restaurant's waiters. The order header shows status, waiter, created time, the discount percent (with a clear loyalty-discount marker when it applies) and, once closed, the closed time.

### Acceptance criteria

- [ ] The new endpoint returns the order or one of two distinguishable 404s, and backend tests cover both.
- [ ] The "can open order" rule is unit-tested: Confirmed, same Kyiv day, no order.
- [ ] The disabled state shows a readable reason.
- [ ] The waiter picker lists only this restaurant's waiters.
- [ ] After opening, the card shows the order header, and the reservation's `orderId` is reflected.
- [ ] The 10% loyalty discount is clearly marked when present.

---

## Phase 10: Order lines and totals

**User stories**: 48, 49, 50, 51, 52, 53, 54, 56, 61, 62, 65

### What to build

The open order gets a lines table showing dish, quantity, locked unit price and line total, with a note that prices are locked when a dish is added. A menu picker lists this restaurant's available menu items, grouped by category, searchable, and showing current prices. Adding a dish that is already on the order increases that line's quantity instead of adding a new line. Quantity can be changed with +/− or typed (1–1000), and lines can be removed. After every change, the order returned by the server is written into the cache, and subtotal, discount percent, discount amount and total are shown in UAH with two decimals. A 409 reloads the order and tells the admin to redo the change. Controls are disabled while a change is in flight.

### Acceptance criteria

- [ ] The menu picker is grouped by category, searchable, and shows prices.
- [ ] Adding an existing dish increases its quantity, so there is one line per dish.
- [ ] Quantity is limited to 1–1000 for both buttons and typed values.
- [ ] Totals come only from server responses (no client arithmetic) and use UAH with 2 decimals.
- [ ] A flow test covers add → change quantity → remove, including the 409 reload-and-notify path and a 422.
- [ ] Mutations write the returned order into the cache without an extra refetch.

---

## Phase 11: Change the waiter and close the order

**User stories**: 57, 58, 59, 60

### What to build

An open order allows changing its waiter, using the same waiter picker as when opening. "Close order" is disabled while the order has no lines and asks for confirmation. After closing, the order section and the reservation section become read-only, the closed time is shown, and the reservation status shows Completed. The day list is invalidated.

### Acceptance criteria

- [ ] Changing the waiter updates the order header from the server response.
- [ ] Close is disabled while there are no lines (rule unit-tested) and requires confirmation.
- [ ] After closing, all order and reservation controls are hidden or disabled, and the status reads Completed.
- [ ] A flow test covers open → add → close end to end, including 422 and 409 on close.
