import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { apiUrl, server } from '../../test/server';
import { renderApp } from '../../test/render';
import { queryKeys } from '../../api/queryKeys';
import { addDays, todayInKyiv } from '../../lib/time';

const kyiv = { id: 1, name: 'Smak Kyiv', address: 'Sobornyi St, 44, Kyiv', openTime: '10:00:00', closeTime: '23:00:00', closesAfterMidnight: false };

// An order can be opened only on the reservation's own Kyiv day, so the dates follow the real clock.
const TODAY = todayInKyiv();
const at = (date: string, time: string) => `${date}T${time}`;

type Status = 'Created' | 'Confirmed' | 'Completed' | 'Cancelled' | 'NoShow';
const reservation = (over: Partial<{ status: Status; startsAt: string; endsAt: string; orderId: number | null }> = {}) => ({
  id: 12, customerId: 7, customerName: 'Taras Shevchuk', tableId: 3, tableNumber: 5, restaurantId: 1,
  startsAt: at(TODAY, '12:00:00'), endsAt: at(TODAY, '14:00:00'), durationMinutes: 120, guestCount: 4,
  status: 'Confirmed' as Status, orderId: null as number | null,
  ...over,
});

const order = (over: Partial<Record<string, unknown>> = {}) => ({
  id: 31, reservationId: 12, restaurantId: 1, waiterId: 4, status: 'Open',
  createdAt: at(TODAY, '12:05:41.123456'), closedAt: null as string | null, items: [],
  subtotal: 0, discountPercent: 0, discountAmount: 0, total: 0,
  ...over,
});

const waiters = [
  { id: 4, name: 'Oksana Lysenko', restaurantId: 1, position: 'Waiter' },
  { id: 6, name: 'Petro Hnatiuk', restaurantId: 1, position: 'Waiter' },
];

/**
 * A tiny in-memory API for reservation 12 and its order. Opening the order (or the `openFails` answer)
 * changes what later GETs return. Records the waiter queries and the bodies posted.
 */
function serve(
  initial: ReturnType<typeof reservation>,
  options: {
    existingOrder?: ReturnType<typeof order>;
    openFails?: { status: number; body: object; thenReservation?: Partial<ReturnType<typeof reservation>> };
    staff?: typeof waiters;
  } = {},
) {
  let current = initial;
  let currentOrder = options.existingOrder ?? null;
  const calls = { getReservation: 0, open: [] as unknown[], employeeQueries: [] as string[] };
  server.use(
    http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
    http.get(apiUrl('/reservations/12'), () => {
      calls.getReservation += 1;
      return HttpResponse.json(current);
    }),
    http.get(apiUrl('/reservations/12/order'), () =>
      currentOrder
        ? HttpResponse.json(currentOrder)
        : HttpResponse.json({ status: 404, title: 'Not found', detail: 'Reservation 12 has no order yet.' }, { status: 404 }),
    ),
    http.get(apiUrl('/employees'), ({ request }) => {
      const query = new URL(request.url).searchParams;
      calls.employeeQueries.push(query.toString());
      // The API filters by restaurant and position; answer only for the expected query.
      return query.get('restaurantId') === '1' && query.get('position') === 'Waiter'
        ? HttpResponse.json(options.staff ?? waiters)
        : HttpResponse.json([{ id: 9, name: 'Manager Mykola', restaurantId: 1, position: 'Manager' }]);
    }),
    http.post(apiUrl('/reservations/12/order'), async ({ request }) => {
      const body = (await request.json()) as { waiterId: number };
      calls.open.push(body);
      if (options.openFails) {
        current = { ...current, ...options.openFails.thenReservation };
        if (current.orderId !== null) currentOrder = order({ id: current.orderId });
        return HttpResponse.json(options.openFails.body, { status: options.openFails.status });
      }
      currentOrder = order({ waiterId: body.waiterId });
      current = { ...current, orderId: currentOrder.id };
      return HttpResponse.json(currentOrder, { status: 201 });
    }),
  );
  return calls;
}

const orderSection = () => screen.getByRole('region', { name: 'Order' });
const openButton = () => within(orderSection()).getByRole('button', { name: 'Open order' });
/** The value of a header field (without its label). */
const orderField = (label: string) => within(orderSection()).getByTestId(`order-field-${label.toLowerCase()}`);

async function openCard() {
  const app = renderApp('/reservations/12');
  await screen.findByRole('heading', { name: 'Reservation #12' });
  return app;
}

function seedDayList(queryClient: ReturnType<typeof renderApp>['queryClient']) {
  const key = queryKeys.dayReservations({ restaurantId: 1, date: TODAY, page: 1, pageSize: 20 });
  queryClient.setQueryData(key, { items: [], page: 1, pageSize: 20, totalCount: 0 });
  return () => queryClient.getQueryState(key)?.isInvalidated;
}

describe('Opening an order', () => {
  it("opens an order for a Confirmed reservation on its day with one of the restaurant's waiters", async () => {
    const calls = serve(reservation());
    const user = userEvent.setup();
    const { queryClient } = await openCard();
    const listInvalidated = seedDayList(queryClient);

    expect(within(orderSection()).getByTestId('order-indicator')).toHaveTextContent('No order');
    expect(screen.queryByTestId('open-order-reason')).not.toBeInTheDocument();
    await user.click(openButton());

    const dialog = await screen.findByRole('dialog', { name: 'Open order' });
    expect(dialog).toHaveTextContent('Table #5, Taras Shevchuk.');
    const select = await within(dialog).findByRole('combobox', { name: /Waiter/ });
    const options = within(select)
      .getAllByRole('option')
      .filter((o) => !(o as HTMLOptionElement).disabled)
      .map((o) => o.textContent);
    expect(options).toEqual(['Oksana Lysenko', 'Petro Hnatiuk']);
    expect(calls.employeeQueries).toContain('restaurantId=1&position=Waiter');

    await user.selectOptions(select, 'Petro Hnatiuk');
    await user.click(within(dialog).getByRole('button', { name: 'Open order' }));

    expect(await screen.findByText('Order #31 opened.')).toBeInTheDocument();
    expect(calls.open).toEqual([{ waiterId: 6 }]);
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(within(orderSection()).getByTestId('order-indicator')).toHaveTextContent('Order #31');
    expect(orderField('Status')).toHaveTextContent('Open');
    expect(orderField('Waiter')).toHaveTextContent('Petro Hnatiuk');
    expect(orderField('Opened')).toHaveTextContent(/^12:05$/);
    expect(orderField('Discount')).toHaveTextContent('None');
    expect(within(orderSection()).queryByRole('group', { name: 'Closed' })).not.toBeInTheDocument();
    expect(screen.queryByTestId('loyalty-discount')).not.toBeInTheDocument();
    expect(within(orderSection()).queryByRole('button', { name: 'Open order' })).not.toBeInTheDocument();
    // The reservation now has an order, so it can't be cancelled or marked no-show any more.
    expect(screen.queryByRole('toolbar', { name: 'Reservation actions' })).not.toBeInTheDocument();
    expect(queryClient.getQueryData<{ orderId: number }>(queryKeys.reservation(12))?.orderId).toBe(31);
    expect(listInvalidated()).toBe(true);
  });

  it('asks for a waiter before sending anything', async () => {
    const calls = serve(reservation());
    const user = userEvent.setup();
    await openCard();

    await user.click(openButton());
    const dialog = await screen.findByRole('dialog', { name: 'Open order' });
    await within(dialog).findByRole('combobox', { name: /Waiter/ });
    await user.click(within(dialog).getByRole('button', { name: 'Open order' }));

    expect(await within(dialog).findByText('Choose the waiter who will serve the table.')).toBeInTheDocument();
    expect(calls.open).toEqual([]);
  });

  it('tells the admin when the restaurant has no waiters', async () => {
    serve(reservation(), { staff: [] });
    const user = userEvent.setup();
    await openCard();

    await user.click(openButton());
    const dialog = await screen.findByRole('dialog', { name: 'Open order' });

    expect(await within(dialog).findByTestId('no-waiters')).toHaveTextContent('This restaurant has no waiters yet.');
    expect(within(dialog).queryByRole('combobox')).not.toBeInTheDocument();
  });

  it.each([
    {
      name: 'a Created reservation',
      r: reservation({ status: 'Created' }),
      reason: 'Confirm the reservation first: an order can be opened only for a Confirmed reservation.',
    },
    {
      name: 'a reservation on a later day',
      r: reservation({ startsAt: at(addDays(TODAY, 1), '12:00:00'), endsAt: at(addDays(TODAY, 1), '14:00:00') }),
      reason: 'An order can be opened only on the day of the reservation,',
    },
    {
      name: 'a reservation on an earlier day',
      r: reservation({ startsAt: at(addDays(TODAY, -1), '12:00:00'), endsAt: at(addDays(TODAY, -1), '14:00:00') }),
      reason: 'has passed. An order could be opened only on that day.',
    },
    {
      name: 'a cancelled reservation',
      r: reservation({ status: 'Cancelled' }),
      reason: 'This reservation is cancelled, so an order can no longer be opened.',
    },
  ])('disables "Open order" with the reason for $name', async ({ r, reason }) => {
    serve(r);
    await openCard();

    expect(openButton()).toBeDisabled();
    expect(screen.getByTestId('open-order-reason')).toHaveTextContent(reason);
    expect(openButton()).toHaveAttribute('aria-describedby', 'open-order-reason');
  });

  it('shows a 422 as the server detail and keeps the dialog open to pick another waiter', async () => {
    const detail = 'Waiter 6 works at restaurant 2, not at the reservation\'s restaurant 1.';
    const calls = serve(reservation(), { openFails: { status: 422, body: { status: 422, title: 'Business rule violated', detail } } });
    const user = userEvent.setup();
    await openCard();

    await user.click(openButton());
    const dialog = await screen.findByRole('dialog', { name: 'Open order' });
    await user.selectOptions(await within(dialog).findByRole('combobox', { name: /Waiter/ }), 'Petro Hnatiuk');
    await user.click(within(dialog).getByRole('button', { name: 'Open order' }));

    expect(await screen.findByText(detail)).toBeInTheDocument();
    expect(screen.getByText('Could not open the order')).toBeInTheDocument();
    expect(calls.open).toHaveLength(1);
    expect(screen.getByRole('dialog', { name: 'Open order' })).toBeInTheDocument();
    expect(within(orderSection()).getByTestId('order-indicator')).toHaveTextContent('No order');
  });

  it('on a 409 says an order was opened elsewhere and reloads the reservation with that order', async () => {
    const calls = serve(reservation(), {
      openFails: {
        status: 409,
        body: { status: 409, title: 'Duplicate value', detail: 'This reservation already has an order.' },
        thenReservation: { orderId: 31 },
      },
    });
    const user = userEvent.setup();
    await openCard();
    const loadsBefore = calls.getReservation;

    await user.click(openButton());
    const dialog = await screen.findByRole('dialog', { name: 'Open order' });
    await user.selectOptions(await within(dialog).findByRole('combobox', { name: /Waiter/ }), 'Oksana Lysenko');
    await user.click(within(dialog).getByRole('button', { name: 'Open order' }));

    expect(
      await screen.findByText('An order was just opened for this reservation elsewhere. The reservation has been reloaded.'),
    ).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(calls.getReservation).toBeGreaterThan(loadsBefore);
    await waitFor(() => expect(within(orderSection()).getByTestId('order-indicator')).toHaveTextContent('Order #31'));
    expect(await within(orderSection()).findByText('Oksana Lysenko')).toBeInTheDocument();
  });
});

describe('Order header', () => {
  it("loads the reservation's order and shows its status, waiter and opened time", async () => {
    serve(reservation({ orderId: 31 }), { existingOrder: order() });
    await openCard();

    expect(await within(orderSection()).findByText('Oksana Lysenko')).toBeInTheDocument();
    expect(orderField('Status')).toHaveTextContent('Open');
    expect(orderField('Opened')).toHaveTextContent(/^12:05$/);
    expect(orderField('Discount')).toHaveTextContent('None');
  });

  it('clearly marks the 10% loyalty discount', async () => {
    serve(reservation({ orderId: 31 }), { existingOrder: order({ discountPercent: 10 }) });
    await openCard();

    const marker = await screen.findByTestId('loyalty-discount');
    expect(marker).toHaveTextContent('Loyalty discount 10%');
    expect(marker).toHaveTextContent('5 or more completed visits');
    expect(orderField('Discount')).toHaveTextContent('10%');
  });

  it('shows the closed time of a closed order, with the date when it closed after midnight', async () => {
    const tomorrow = addDays(TODAY, 1);
    serve(reservation({ status: 'Completed', orderId: 31 }), {
      existingOrder: order({ status: 'Closed', closedAt: at(tomorrow, '00:40:02.5') }),
    });
    await openCard();

    await within(orderSection()).findByText('Oksana Lysenko');
    expect(orderField('Status')).toHaveTextContent('Closed');
    expect(orderField('Closed')).toHaveTextContent(/^00:40, \w+ \d+ \w+ \d{4}$/);
  });

  it('names the waiter by id when they are no longer a waiter of this restaurant', async () => {
    serve(reservation({ orderId: 31 }), { existingOrder: order({ waiterId: 99 }) });
    await openCard();

    await waitFor(() => expect(orderField('Waiter')).toHaveTextContent('Waiter #99'));
  });

  it('shows an error with retry when the order cannot be loaded', async () => {
    serve(reservation({ orderId: 31 }));
    server.use(
      http.get(apiUrl('/reservations/12/order'), () =>
        HttpResponse.json({ status: 500, title: 'Server error', detail: 'An unexpected error occurred.' }, { status: 500 }),
      ),
    );
    await openCard();

    expect(await within(orderSection()).findByText('Could not load the order')).toBeInTheDocument();
    expect(within(orderSection()).getByRole('button', { name: /retry/i })).toBeInTheDocument();
  });
});
