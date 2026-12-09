# PRD: Restaurant Administrator Web UI

## Problem Statement

A restaurant administrator has no usable interface to the reservations system. The only way to work with it is Swagger, which needs raw IDs, hand-written JSON and ISO timestamps, and returns errors as bare ProblemDetails. Answering a guest at the front desk ("Do you have a table for four at 19:30?"), checking who is booked tonight, or ringing up a table's order means chaining several API calls by hand. That is slow and easy to get wrong.

There is also a gap in the API: once a reservation has an order, the admin cannot find that order from the reservation. No endpoint returns the order for a reservation, and the reservation response does not carry an order id.

## Solution

A small, single-page web app for restaurant administrators, built with React, TypeScript and Vite, using Mantine for components. It covers three workflows:

1. **Day view.** Pick a restaurant and a day, then see that day's reservations as a list ordered by start time, with a status filter and paging.
2. **Create reservation.** Enter date, time, duration and number of guests, see which tables are free, pick one, pick an existing customer, and book.
3. **Reservation card.** See one reservation in full. Run its allowed status actions (confirm, cancel, no-show, edit). Work with its order: open it with a waiter, add dishes, change quantities, remove lines, change the waiter, and close it. The totals, discount and locked prices come from the server.

The app calls the existing REST API and treats it as the source of truth. A small backend change adds the missing link from a reservation to its order. The UI lives in this repository and runs in its own container in docker-compose. That container serves the static app and proxies API calls, so the browser only talks to one origin and the API needs no CORS.

## User Stories

### Restaurant and day selection
1. As an administrator, I want to pick a restaurant from a list of all restaurants, so that I only see the bookings of the place I manage.
2. As an administrator, I want each restaurant to show its name and address, so that I can tell branches with similar names apart.
3. As an administrator, I want to see the selected restaurant's opening hours, including "closes after midnight", so that I know which times can be booked.
4. As an administrator, I want the day to default to today in Kyiv time, so that I land on tonight's bookings without extra clicks.
5. As an administrator, I want to move to the previous or next day with one click, so that I can look ahead quickly.
6. As an administrator, I want to pick any day from a calendar, so that I can jump to a specific date.
7. As an administrator, I want the selected restaurant and day kept in the URL, so that a page reload, the back button or a shared link brings me back to the same view.

### Day view of reservations
8. As an administrator, I want to see the day's reservations ordered by start time, so that I can follow the evening in order.
9. As an administrator, I want each row to show start and end time, table number, customer name, guest count, duration and status, so that I can answer most questions without opening the reservation.
10. As an administrator, I want statuses shown as colour-coded badges, so that I can tell Created, Confirmed, Completed, Cancelled and No-show apart at a glance.
11. As an administrator, I want to filter the list by status, so that I can, for example, see only unconfirmed bookings.
12. As an administrator, I want the list paged with a total count, so that busy days stay fast and I know how many bookings there are.
13. As an administrator, I want to click a row to open the reservation card, so that I can act on that booking.
14. As an administrator, I want a clear empty state when there are no reservations, so that I know the list loaded and is simply empty.
15. As an administrator, I want a clear error state with a retry button when loading fails, so that I am not left looking at a blank screen.
16. As an administrator, I want a "New reservation" button on the day view, pre-filled with the selected restaurant and day, so that I can book straight from the list.

### Creating a reservation with available-table search
17. As an administrator, I want to enter date, start time, duration and guest count to search for free tables, so that I can answer a guest's request immediately.
18. As an administrator, I want the start-time picker to offer 15-minute steps within the restaurant's opening hours, so that I don't choose impossible times.
19. As an administrator, I want duration presets (1h, 1.5h, 2h, 3h) plus a custom value from 30 to 360 minutes, so that common bookings are one click.
20. As an administrator, I want the duration to default to 120 minutes, so that it matches the system default.
21. As an administrator, I want dates in the past or more than 30 days ahead to be disabled in the date picker, so that I don't search slots the system will reject.
22. As an administrator, I want overnight restaurants handled correctly, so that a 01:00 slot is treated as part of the previous evening's opening hours.
23. As an administrator, I want to see the free tables with their number and seat count, ordered by number, so that I can pick the best fit.
24. As an administrator, I want a helpful message when no tables are free, explaining that the slot may be full, outside opening hours or out of the booking window, so that I can suggest another time.
25. As an administrator, I want changing any search input to clear the previous results, so that I never book from stale availability.
26. As an administrator, I want to search for an existing customer by name or phone prefix, so that I can attach the booking to the right person.
27. As an administrator, I want customer search results to show name and phone, so that I can tell customers with the same name apart.
28. As an administrator, I want the guest count limited to the chosen table's seats, so that I can't book more guests than fit.
29. As an administrator, I want to see a summary (restaurant, table, date, time, duration, guests, customer) before I confirm, so that I can check the booking.
30. As an administrator, after a successful booking I want to land on the new reservation's card with a success notification, so that I can confirm it or open an order straight away.
31. As an administrator, if someone else took the table in the meantime (a conflict error), I want to be told and have availability refreshed, so that I can pick another table without starting over.
32. As an administrator, I want rule violations, such as a visit that doesn't fit the opening hours, shown as the server's readable message, so that I understand why the booking was refused.

### Reservation card
33. As an administrator, I want to see the reservation's restaurant, table number, customer name, start and end time, duration, guest count and status, so that I have the whole booking in one place.
34. As an administrator, I want to see only the actions the current status and time allow, so that I'm not offered actions that will fail.
35. As an administrator, I want to confirm a Created reservation before its start time, so that it can later get an order.
36. As an administrator, I want to cancel a Created or Confirmed reservation before its start, when it has no order, so that I free the table.
37. As an administrator, I want to mark a Created or Confirmed reservation as No-show at or after its start time, when it has no order, so that the record reflects reality.
38. As an administrator, I want destructive actions (cancel, no-show) to ask for confirmation, so that I don't trigger them by accident.
39. As an administrator, I want to edit the table, start time, duration and guest count while the reservation can still be edited, so that I can handle guests' changes.
40. As an administrator, I want the edit form to reuse the available-table search, so that I only move the booking to a table that is free.
41. As an administrator, I want a link back to the day view for this reservation's restaurant and day, so that I can return to the list.
42. As an administrator, I want final statuses (Completed, Cancelled, No-show) shown read-only, so that I know nothing more can be done.

### Order on the reservation card
43. As an administrator, I want to see whether the reservation already has an order, so that I don't try to open a second one.
44. As an administrator, I want to open an order for a Confirmed reservation on its day by picking a waiter of this restaurant, so that the table can start ordering.
45. As an administrator, I want the waiter picker to list only this restaurant's waiters, so that I can't pick a manager or someone from another branch.
46. As an administrator, I want the "Open order" action to be unavailable, with a reason, when the reservation isn't Confirmed or isn't today, so that I understand why.
47. As an administrator, I want to see the order's status, waiter, created time and (when closed) closed time, so that I know where the order stands.
48. As an administrator, I want to see each order line with dish name, quantity, locked unit price and line total, so that the bill is clear.
49. As an administrator, I want to add a dish by picking from this restaurant's available menu items, grouped by category and searchable, so that I find dishes quickly.
50. As an administrator, I want each menu item in the picker to show its current price, so that I know what will be charged.
51. As an administrator, I want adding a dish that is already on the order to increase that line's quantity, so that the order has one line per dish.
52. As an administrator, I want to change a line's quantity with +/− buttons or by typing a number (1–1000), so that corrections are quick.
53. As an administrator, I want to remove a line, so that I can undo a dish added by mistake.
54. As an administrator, I want the subtotal, discount percent, discount amount and total shown in UAH with two decimal places after every change, so that I always see the current bill.
55. As an administrator, I want the 10% loyalty discount, when it applies, to be clearly marked, so that I can tell the guest.
56. As an administrator, I want to see that unit prices are locked at the moment each dish was added, so that menu price changes don't surprise me.
57. As an administrator, I want to change the waiter on an open order, so that I can handle shift changes.
58. As an administrator, I want to close the order after confirming, so that the bill is final and the reservation becomes Completed.
59. As an administrator, I want "Close order" disabled while the order has no lines, so that I don't hit a rule error.
60. As an administrator, after closing I want the order and reservation shown read-only, with the reservation status Completed, so that the result is obvious.
61. As an administrator, if the order was changed elsewhere at the same time (a 409 concurrency conflict), I want the order reloaded and to be told to redo my change, so that I never overwrite someone else's edit unknowingly.
62. As an administrator, I want buttons disabled and a loading indicator shown while a change is in flight, so that I don't send the same change twice.

### Cross-cutting
63. As an administrator, I want every server error shown as a readable notification (the 422 detail, a friendly 404 or 409 text, or field errors from 400 next to the fields), so that I always know what went wrong.
64. As an administrator, I want all times shown in Kyiv local time in 24-hour format, so that they match the restaurant's clock regardless of my device's time zone.
65. As an administrator, I want money shown as UAH with two decimals, so that amounts match the receipt.
66. As an administrator, I want the app to work well on a desktop or laptop at the front desk, and to stay usable on a tablet, so that I can use whatever device is at hand.
67. As a developer, I want the frontend's API types generated from the backend's OpenAPI spec, so that a contract change breaks the frontend build, not the running app.
68. As a developer, I want to run the UI locally against the API with one command and no CORS setup, so that development is simple.
69. As an operator, I want the UI to start as part of docker-compose alongside the API, so that one command brings up the whole system.

## Implementation Decisions

### Framework and libraries
- **React + TypeScript + Vite.** This was chosen because the UI is a client of the existing REST API, the API publishes an OpenAPI spec we can generate types from, and the ecosystem fits an admin CRUD UI. Blazor WebAssembly and Razor Pages were considered and rejected: Blazor has a heavier first load and fewer UI components, and Razor Pages tempts the code to skip the API.
- **Mantine** for components: tables, modals, notifications, forms, and the date and time pickers in its dates package.
- **TanStack Query** for server state. Query keys are built from restaurant, date, status and page (for lists) and from reservation id and order id (for details). Every order change returns the full order, which is written straight into the cache instead of being refetched. Reservation changes invalidate the day list and the reservation detail.
- **React Router**, with the URL as the source of truth for selected restaurant, date, status filter, page and the open reservation.
- **openapi-typescript** to generate types from the API's swagger.json, plus a small typed fetch wrapper (e.g. openapi-fetch). Generation is a script run against a running Development API, and the generated file is committed.
- UI text is in English only. Translation support is not needed.

### Backend changes (in scope for this PRD)
- **New endpoint: get the order for a reservation.** It returns the reservation's order in the same shape as the existing order response, or 404 when the reservation has no order. A 404 for an unknown reservation must be told apart from a 404 for "no order yet" in the problem detail text.
- **Order id on reservations.** Both the reservation detail response and the reservation list item gain a nullable `orderId`, so the list and the card know whether an order exists without an extra call.
- **Customer name and table number on the reservation detail.** The reservation detail response gains `customerName` and `tableNumber`, matching the list item, so the card does not need extra lookups.
- No CORS policy is added. The UI is served from the same origin through a reverse proxy.
- Domain tests and API behaviour stay as they are. The new fields are additive and don't break existing clients.

### Repository layout and delivery
- The UI is a new top-level frontend folder in this repository, next to the .NET solution and separate from it.
- **Development:** the Vite dev server proxies an `/api` prefix to the API's Development address and strips the prefix, because the API's routes have no prefix.
- **docker-compose:** a new web service is added. A multi-stage image builds the static files with Node and serves them with nginx, which also proxies `/api` to the API service. Its port is configurable like the API port, and it works for Staging and Production through the existing env-file pattern.
- The UI never calls the API directly by absolute URL. All calls go through the relative `/api` base path.

### Screens (routes)
- **Restaurant picker.** The root route lists restaurants and leads to the day view.
- **Day view.** URL parameters are restaurant, date, status and page. It uses the existing paged reservation list filtered by restaurant and date, with a page size of 20 (user-selectable up to 100).
- **New reservation.** This is a page, or a modal on the day view, with a step for searching tables and choosing one, a step for choosing the customer, and a confirm step.
- **Reservation card.** A page keyed by reservation id, with a reservation section and an order section.

### Frontend modules
- **API client module:** generated types; a fetch wrapper that turns ProblemDetails into a typed error (status, title, detail, field errors, traceId); and one function per endpoint the UI uses.
- **Time module:** a small, well-tested module for Kyiv-local wall-clock values. It formats "HH:mm" and dates, builds `startsAt` values without an offset from date + time, works out the 15-minute time steps inside opening hours (including overnight restaurants, where times after midnight belong to the previous day's opening), and limits the bookable date range to today through today + 30 days. "Today" is computed in the Europe/Kyiv zone, not the browser's zone.
- **Rules module:** pure functions that mirror the domain rules for the UI only: which reservation actions are available given status, start time, now and whether an order exists; whether an order can be opened; whether it can be closed. The server stays the authority, and these functions only decide what to show and disable.
- **Money formatting:** UAH with 2 decimals. Totals always come from the server and are never computed on the client.
- **Feature components:** restaurant/day selector, reservation list, available-table search form + results, customer search picker, reservation details + actions, order panel (lines, menu picker, waiter picker, totals, close).

### Error-handling contract
- **400:** field errors go next to the matching form inputs. Anything not tied to a field goes into a notification.
- **404:** the screen shows "not found" with a link back.
- **409:** a notification is shown and the affected data reloaded (availability, the order, or the reservation). The message depends on the situation: "table was just taken" or "order was changed elsewhere".
- **422:** the server's `detail` is shown as is.
- **Network or 5xx errors:** a generic notification with a retry where it makes sense. The traceId is shown in small print to help with support.

### Customer selection
- A search-as-you-type picker uses the paged customer search (name contains / phone starts with), with a debounce and the first page of results.
- Customers cannot be created from the UI. If none is found, the admin is told the customer must exist first.

### Testing
- Vitest + React Testing Library + MSW (Mock Service Worker) mocking the API at the network level.
- The time and rules modules get exhaustive unit tests, including overnight hours, the 30-day window, the start-time boundary and the gating of each status action.
- Flow tests cover the key workflows against mocked responses:
  - day view loads, filters and pages;
  - table search → pick → customer → book, including the "table just taken" 409;
  - card actions;
  - order open → add → change quantity → remove → close, including the 422 and 409 cases.
- Backend: the new order-for-reservation endpoint and the new response fields are covered in the same style as the existing tests.

## Out of Scope

- Authentication, authorization and per-restaurant admin accounts. The UI is open, the same as the API. Anyone who can reach the web container can use it, so it should not be exposed publicly as it is.
- Creating, editing or deleting customers, restaurants, tables, menu items or employees from the UI.
- Reports (revenue, average check per waiter, top dishes).
- Deleting reservations or deleting orders.
- Manually completing a reservation without an order.
- A timeline or floor-plan view of tables.
- Real-time updates (push or websockets). Data refreshes when the page is focused, after changes, and on manual reload.
- Translation and languages other than English.
- A layout for phones. The target is desktop, with tablet as a nice-to-have.
- End-to-end browser tests against the real API (Playwright).
- Printing receipts and taking payments.

## Further Notes

- **Order-opening rule.** An order can be opened only on the reservation's own day (Kyiv) and only for a Confirmed reservation. A typical admin flow is: book → confirm (any time before the start) → on the day, open the order when the guests sit down. The UI should make that sequence obvious.
- **Discount.** The discount is decided when the order is opened (10% at 5+ completed visits to this restaurant) and never recalculated. The UI only displays it.
- **Concurrency.** The API's optimistic locking happens on the server within one request, and clients send no version token. "Reload and retry" on 409 is therefore the whole client-side strategy.
- **Overnight days.** For a restaurant that closes after midnight, the day view for date D lists reservations whose start date is D, as the list endpoint filters them. The time picker for D offers times from opening until closing on the next morning. Times after midnight belong to D's opening, which matches how the available-table endpoint reads them.
- **Existing docs.** Earlier PRDs live in `prd/`, and the API PRD marks a frontend as out of scope. This PRD replaces that line for the admin workflows above. A follow-up can break it into tracer-bullet phases with the prd-to-plan skill.
