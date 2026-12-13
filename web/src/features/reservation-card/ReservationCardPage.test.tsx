import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { apiUrl, server } from '../../test/server';
import { renderApp } from '../../test/render';

const kyiv = { id: 1, name: 'Smak Kyiv', address: 'Sobornyi St, 44, Kyiv', openTime: '18:00:00', closeTime: '02:00:00', closesAfterMidnight: true };

const reservation = (over: Partial<Record<string, unknown>> = {}) => ({
  id: 12, customerId: 7, customerName: 'Taras Shevchuk', tableId: 3, tableNumber: 5, restaurantId: 1,
  startsAt: '2026-12-10T19:00:00', endsAt: '2026-12-10T20:30:00', durationMinutes: 90, guestCount: 4,
  status: 'Confirmed', orderId: null,
  ...over,
});

/** Serves restaurant 1 and `detail` at its id; any other reservation id is a 404. */
function serve(detail: ReturnType<typeof reservation>) {
  server.use(
    http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
    http.get(apiUrl('/reservations/:id'), ({ params }) =>
      Number(params.id) === detail.id
        ? HttpResponse.json(detail)
        : HttpResponse.json(
            { status: 404, title: 'Not found', detail: `Reservation with id '${String(params.id)}' was not found.` },
            { status: 404 },
          ),
    ),
  );
}

const field = (label: string) => screen.getByRole('group', { name: label });
const location = () => screen.getByTestId('location').textContent;

describe('Reservation card', () => {
  it('opens from a day-view row and shows every field', async () => {
    serve(reservation());
    server.use(
      http.get(apiUrl('/reservations'), () =>
        HttpResponse.json({ items: [reservation()], page: 1, pageSize: 20, totalCount: 1 }),
      ),
    );
    const user = userEvent.setup();
    renderApp('/restaurants/1/day?date=2026-12-10');

    await user.click(await screen.findByTestId('reservation-row-12'));

    expect(location()).toBe('/reservations/12');
    expect(await screen.findByRole('heading', { name: 'Reservation #12' })).toBeInTheDocument();
    expect(await screen.findByText('Smak Kyiv · Sobornyi St, 44, Kyiv')).toBeInTheDocument();
    expect(field('Customer')).toHaveTextContent('Taras Shevchuk');
    expect(field('Table')).toHaveTextContent('#5');
    expect(field('Guests')).toHaveTextContent('4');
    expect(field('Date')).toHaveTextContent('Thursday 10 December 2026');
    expect(field('Time')).toHaveTextContent('19:00–20:30');
    expect(field('Time')).not.toHaveTextContent('next day');
    expect(field('Duration')).toHaveTextContent('1h 30m');
    expect(screen.getByText('Confirmed').closest('[data-status]')).toHaveAttribute('data-status', 'Confirmed');
  });

  it("opens from the customer link in a row, too", async () => {
    serve(reservation());
    server.use(
      http.get(apiUrl('/reservations'), () =>
        HttpResponse.json({ items: [reservation()], page: 1, pageSize: 20, totalCount: 1 }),
      ),
    );
    const user = userEvent.setup();
    renderApp('/restaurants/1/day?date=2026-12-10');

    const link = await screen.findByRole('link', { name: 'Taras Shevchuk' });
    expect(link).toHaveAttribute('href', '/reservations/12');
    await user.click(link);

    expect(location()).toBe('/reservations/12');
    expect(await screen.findByRole('heading', { name: 'Reservation #12' })).toBeInTheDocument();
  });

  it('shows "No order" when the reservation has no order', async () => {
    serve(reservation({ orderId: null }));
    renderApp('/reservations/12');

    const order = await screen.findByRole('region', { name: 'Order' });
    expect(within(order).getByTestId('order-indicator')).toHaveTextContent('No order');
    expect(order).toHaveTextContent('No order has been opened for this reservation yet.');
  });

  it('shows the order id when the reservation has an order', async () => {
    serve(reservation({ orderId: 31 }));
    server.use(
      http.get(apiUrl('/reservations/12/order'), () =>
        HttpResponse.json({
          id: 31, reservationId: 12, restaurantId: 1, waiterId: 4, status: 'Open',
          createdAt: '2026-12-10T19:05:00', closedAt: null, items: [],
          subtotal: 0, discountPercent: 0, discountAmount: 0, total: 0,
        }),
      ),
      http.get(apiUrl('/employees'), () => HttpResponse.json([{ id: 4, name: 'Oksana Lysenko', restaurantId: 1, position: 'Waiter' }])),
    );
    renderApp('/reservations/12');

    const order = await screen.findByRole('region', { name: 'Order' });
    expect(within(order).getByTestId('order-indicator')).toHaveTextContent('Order #31');
    expect(await within(order).findByText('Oksana Lysenko')).toBeInTheDocument();
    expect(within(order).queryByRole('button', { name: 'Open order' })).not.toBeInTheDocument();
  });

  it("links back to the day view of the reservation's restaurant and start date", async () => {
    serve(reservation());
    server.use(
      http.get(apiUrl('/reservations'), () => HttpResponse.json({ items: [], page: 1, pageSize: 20, totalCount: 0 })),
    );
    const user = userEvent.setup();
    renderApp('/reservations/12');

    const back = await screen.findByRole('link', { name: '← Back to Thursday 10 December 2026' });
    expect(back).toHaveAttribute('href', '/restaurants/1/day?date=2026-12-10');
    await user.click(back);

    expect(location()).toBe('/restaurants/1/day?date=2026-12-10');
    expect(await screen.findByText('No reservations on this day.')).toBeInTheDocument();
  });

  it('marks an end after midnight and keeps the back link on the start date', async () => {
    serve(reservation({ startsAt: '2026-12-10T23:30:00', endsAt: '2026-12-11T01:30:00', durationMinutes: 120 }));
    renderApp('/reservations/12');

    await screen.findByRole('heading', { name: 'Reservation #12' });
    expect(field('Time')).toHaveTextContent('23:30–01:30 (next day)');
    expect(field('Date')).toHaveTextContent('Thursday 10 December 2026');
    expect(screen.getByRole('link', { name: /Back to/ })).toHaveAttribute('href', '/restaurants/1/day?date=2026-12-10');
  });

  it.each([
    ['Completed', 'Completed · read-only'],
    ['Cancelled', 'Cancelled · read-only'],
    ['NoShow', 'No-show · read-only'],
  ])('shows a %s reservation as read-only', async (status, title) => {
    serve(reservation({ status, orderId: status === 'Completed' ? 31 : null }));
    renderApp('/reservations/12');

    const notice = await screen.findByTestId('final-status');
    expect(notice).toHaveTextContent(title);
    expect(notice).toHaveTextContent('Its status is final');
  });

  it.each(['Created', 'Confirmed'])('does not mark a %s reservation as read-only', async (status) => {
    serve(reservation({ status }));
    renderApp('/reservations/12');

    await screen.findByRole('heading', { name: 'Reservation #12' });
    expect(screen.queryByTestId('final-status')).not.toBeInTheDocument();
  });

  it('shows a not-found screen with a link back for an unknown id', async () => {
    serve(reservation());
    const user = userEvent.setup();
    server.use(http.get(apiUrl('/restaurants'), () => HttpResponse.json([kyiv])));
    renderApp('/reservations/999');

    expect(await screen.findByRole('heading', { name: 'Reservation not found' })).toBeInTheDocument();
    await user.click(screen.getByRole('link', { name: 'Back to restaurants' }));

    expect(location()).toBe('/');
    expect(await screen.findByText('Smak Kyiv')).toBeInTheDocument();
  });

  it('shows the not-found screen for an id that is not a number, without calling the API', async () => {
    renderApp('/reservations/abc');

    expect(screen.getByRole('heading', { name: 'Reservation not found' })).toBeInTheDocument();
  });

  it('shows an error with the trace id and retries a failed load', async () => {
    let calls = 0;
    server.use(
      http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
      http.get(apiUrl('/reservations/12'), () => {
        calls += 1;
        return calls === 1
          ? HttpResponse.json({ status: 500, title: 'Server error', traceId: 'trace-500' }, { status: 500 })
          : HttpResponse.json(reservation());
      }),
    );
    const user = userEvent.setup();
    renderApp('/reservations/12');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Could not load the reservation');
    expect(alert).toHaveTextContent('Trace id: trace-500');
    await user.click(within(alert).getByRole('button', { name: 'Retry' }));

    expect(await screen.findByRole('heading', { name: 'Reservation #12' })).toBeInTheDocument();
    expect(calls).toBe(2);
  });
});
