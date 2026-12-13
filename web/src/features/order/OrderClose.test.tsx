import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { apiUrl, server } from '../../test/server';
import { renderApp } from '../../test/render';
import { queryKeys } from '../../api/queryKeys';
import { todayInKyiv } from '../../lib/time';

// An order can be opened only on the reservation's own Kyiv day, so the dates follow the real clock.
const TODAY = todayInKyiv();
const kyiv = { id: 1, name: 'Smak Kyiv', address: 'Sobornyi St, 44, Kyiv', openTime: '10:00:00', closeTime: '23:00:00', closesAfterMidnight: false };
const waiters = [
  { id: 4, name: 'Oksana Lysenko', restaurantId: 1, position: 'Waiter' },
  { id: 6, name: 'Petro Hnatiuk', restaurantId: 1, position: 'Waiter' },
];
const menu = [
  { id: 101, restaurantId: 1, name: 'Borscht', category: 'Soups', price: 185.5, isAvailable: true },
  { id: 201, restaurantId: 1, name: 'Varenyky', category: 'Mains', price: 210, isAvailable: true },
];

type Line = { id: number; menuItemId: number; menuItemName: string; quantity: number; unitPrice: number; lineTotal: number };
type Failure = { status: number; body: object; onFail?: () => void };
const problem = (status: number, title: string, detail: string) => ({ status, body: { status, title, detail } });

/**
 * An in-memory API for reservation 12 and its order 31: opening, adding dishes, changing the waiter and
 * closing (which completes the reservation) change what later GETs return. `failNext` answers the next
 * waiter change or close with an error instead.
 */
function serve(options: { withOrder?: { lines?: Line[] } } = {}) {
  const round = (v: number) => Math.round(v * 100) / 100;
  let reservation = {
    id: 12, customerId: 7, customerName: 'Taras Shevchuk', tableId: 3, tableNumber: 5, restaurantId: 1,
    startsAt: `${TODAY}T12:00:00`, endsAt: `${TODAY}T14:00:00`, durationMinutes: 120, guestCount: 4,
    status: 'Confirmed', orderId: options.withOrder ? 31 : (null as number | null),
  };
  let order = options.withOrder
    ? { waiterId: 4, status: 'Open', closedAt: null as string | null, lines: options.withOrder.lines ?? [] }
    : null;
  let nextLineId = 500;
  let failNext: Failure | null = null;
  const calls = { waiterChanges: [] as unknown[], closes: 0, reservationLoads: 0, orderLoads: 0 };

  const snapshot = () => {
    const o = order!;
    const subtotal = round(o.lines.reduce((sum, l) => sum + l.lineTotal, 0));
    return {
      id: 31, reservationId: 12, restaurantId: 1, waiterId: o.waiterId, status: o.status,
      createdAt: `${TODAY}T12:05:41`, closedAt: o.closedAt, items: o.lines.map((l) => ({ ...l })),
      subtotal, discountPercent: 0, discountAmount: 0, total: subtotal,
    };
  };
  const fail = () => {
    const f = failNext!;
    failNext = null;
    f.onFail?.();
    return HttpResponse.json(f.body, { status: f.status });
  };

  server.use(
    http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
    http.get(apiUrl('/reservations/12'), () => {
      calls.reservationLoads += 1;
      return HttpResponse.json(reservation);
    }),
    http.get(apiUrl('/employees'), () => HttpResponse.json(waiters)),
    http.get(apiUrl('/restaurants/1/menu-items'), () => HttpResponse.json(menu)),
    http.get(apiUrl('/reservations/12/order'), () => {
      calls.orderLoads += 1;
      return order
        ? HttpResponse.json(snapshot())
        : HttpResponse.json({ status: 404, title: 'Not found', detail: 'Reservation 12 has no order yet.' }, { status: 404 });
    }),
    http.post(apiUrl('/reservations/12/order'), async ({ request }) => {
      const body = (await request.json()) as { waiterId: number };
      order = { waiterId: body.waiterId, status: 'Open', closedAt: null, lines: [] };
      reservation = { ...reservation, orderId: 31 };
      return HttpResponse.json(snapshot(), { status: 201 });
    }),
    http.post(apiUrl('/orders/31/items'), async ({ request }) => {
      const body = (await request.json()) as { menuItemId: number; quantity: number };
      const dish = menu.find((m) => m.id === body.menuItemId)!;
      order!.lines = [
        ...order!.lines,
        { id: nextLineId++, menuItemId: dish.id, menuItemName: dish.name, quantity: body.quantity, unitPrice: dish.price, lineTotal: round(dish.price * body.quantity) },
      ];
      return HttpResponse.json(snapshot());
    }),
    http.put(apiUrl('/orders/31'), async ({ request }) => {
      const body = (await request.json()) as { waiterId: number };
      calls.waiterChanges.push(body);
      if (failNext) return fail();
      order!.waiterId = body.waiterId;
      return HttpResponse.json(snapshot());
    }),
    http.post(apiUrl('/orders/31/close'), () => {
      calls.closes += 1;
      if (failNext) return fail();
      order!.status = 'Closed';
      order!.closedAt = `${TODAY}T14:10:00`;
      reservation = { ...reservation, status: 'Completed' };
      return HttpResponse.json(snapshot());
    }),
  );

  return {
    calls,
    failNext: (f: Failure) => {
      failNext = f;
    },
    /** Someone else closes the order (e.g. from another device). */
    closeElsewhere: () => {
      order!.status = 'Closed';
      order!.closedAt = `${TODAY}T14:00:00`;
      reservation = { ...reservation, status: 'Completed' };
    },
    /** Someone else hands the order to another waiter. */
    setWaiter: (waiterId: number) => {
      order!.waiterId = waiterId;
    },
  };
}

const borscht: Line = { id: 400, menuItemId: 101, menuItemName: 'Borscht', quantity: 2, unitPrice: 185.5, lineTotal: 371 };

type User = ReturnType<typeof userEvent.setup>;
const orderSection = () => screen.getByRole('region', { name: 'Order' });
const orderField = (label: string) => within(orderSection()).getByTestId(`order-field-${label.toLowerCase()}`);
const closeButton = () => within(orderSection()).getByRole('button', { name: 'Close order' });
const changeWaiterButton = () => within(orderSection()).getByRole('button', { name: 'Change waiter' });

async function openCard() {
  const app = renderApp('/reservations/12');
  await screen.findByRole('heading', { name: 'Reservation #12' });
  return app;
}

async function openCardWithOrder() {
  const app = await openCard();
  await screen.findByRole('group', { name: 'Order totals' });
  await waitFor(() => expect(orderField('Waiter')).toHaveTextContent('Oksana Lysenko'));
  return app;
}

function seedDayList(queryClient: ReturnType<typeof renderApp>['queryClient']) {
  const key = queryKeys.dayReservations({ restaurantId: 1, date: TODAY, page: 1, pageSize: 20 });
  queryClient.setQueryData(key, { items: [], page: 1, pageSize: 20, totalCount: 0 });
  return () => queryClient.getQueryState(key)?.isInvalidated;
}

async function confirmClose(user: User) {
  await waitFor(() => expect(closeButton()).toBeEnabled());
  await user.click(closeButton());
  const dialog = await screen.findByRole('dialog', { name: 'Close order' });
  await user.click(within(dialog).getByRole('button', { name: 'Close order' }));
}

describe('Closing an order', () => {
  it('opens an order, adds a dish and closes it, leaving the order and reservation read-only and Completed', async () => {
    const api = serve();
    const user = userEvent.setup();
    const { queryClient } = await openCard();
    const listInvalidated = seedDayList(queryClient);

    // Open the order with a waiter.
    await user.click(within(orderSection()).getByRole('button', { name: 'Open order' }));
    const openDialog = await screen.findByRole('dialog', { name: 'Open order' });
    await user.selectOptions(await within(openDialog).findByRole('combobox', { name: /Waiter/ }), 'Oksana Lysenko');
    await user.click(within(openDialog).getByRole('button', { name: 'Open order' }));
    await screen.findByRole('group', { name: 'Order totals' });

    // An empty order can't be closed.
    expect(closeButton()).toBeDisabled();
    expect(screen.getByTestId('close-order-reason')).toHaveTextContent('Add at least one dish before closing the order.');
    expect(closeButton()).toHaveAttribute('aria-describedby', 'close-order-reason');

    // Add a dish: now it can.
    const dishInput = screen.getByRole('combobox', { name: 'Add a dish' });
    await waitFor(() => expect(dishInput).toBeEnabled());
    await user.click(dishInput);
    await user.type(dishInput, 'bor');
    await user.click(await screen.findByRole('option', { name: /Borscht/ }));
    await screen.findByTestId('order-line-101');
    await waitFor(() => expect(closeButton()).toBeEnabled());
    expect(screen.queryByTestId('close-order-reason')).not.toBeInTheDocument();

    // Close asks first and shows the total.
    await user.click(closeButton());
    const dialog = await screen.findByRole('dialog', { name: 'Close order' });
    expect(dialog).toHaveTextContent('Close order #31 with a total of');
    expect(dialog).toHaveTextContent(/185[.,]50/);
    await user.click(within(dialog).getByRole('button', { name: 'Close order' }));

    expect(await screen.findByText('Order #31 closed. The reservation is completed.')).toBeInTheDocument();
    expect(api.calls.closes).toBe(1);
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

    // The order is read-only and shows when it closed.
    expect(orderField('Status')).toHaveTextContent('Closed');
    expect(orderField('Closed')).toHaveTextContent(/^14:10$/);
    expect(within(orderSection()).queryByRole('toolbar', { name: 'Order actions' })).not.toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Add a dish' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Remove|Increase|Decrease/ })).not.toBeInTheDocument();
    expect(screen.getByTestId('order-line-101')).toHaveTextContent('Borscht');

    // The reservation reads Completed, with no actions left.
    expect(screen.getByTestId('final-status')).toHaveTextContent('Completed · read-only');
    expect(screen.queryByRole('toolbar', { name: 'Reservation actions' })).not.toBeInTheDocument();
    expect(queryClient.getQueryData<{ status: string }>(queryKeys.reservation(12))?.status).toBe('Completed');
    expect(listInvalidated()).toBe(true);
  });

  it('sends nothing when the admin backs out of the confirmation', async () => {
    const api = serve({ withOrder: { lines: [borscht] } });
    const user = userEvent.setup();
    await openCardWithOrder();

    await user.click(closeButton());
    const dialog = await screen.findByRole('dialog', { name: 'Close order' });
    await user.click(within(dialog).getByRole('button', { name: 'Back' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(api.calls.closes).toBe(0);
    expect(orderField('Status')).toHaveTextContent('Open');
  });

  it("shows a 422 as the server's detail and reloads the order and reservation", async () => {
    const api = serve({ withOrder: { lines: [borscht] } });
    const detail = 'Order 31 is already closed.';
    api.failNext({ ...problem(422, 'Business rule violated', detail), onFail: api.closeElsewhere });
    const user = userEvent.setup();
    await openCardWithOrder();
    const reservationLoads = api.calls.reservationLoads;

    await confirmClose(user);

    expect(await screen.findByText(detail)).toBeInTheDocument();
    expect(screen.getByText('Could not close the order')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(orderField('Status')).toHaveTextContent('Closed'));
    expect(api.calls.reservationLoads).toBeGreaterThan(reservationLoads);
    await waitFor(() => expect(screen.getByTestId('final-status')).toHaveTextContent('Completed'));
    expect(within(orderSection()).queryByRole('toolbar', { name: 'Order actions' })).not.toBeInTheDocument();
  });

  it('on a 409 reloads the order and asks the admin to redo the change', async () => {
    const api = serve({ withOrder: { lines: [borscht] } });
    api.failNext({
      ...problem(409, 'Concurrency conflict', 'The order was modified by another request.'),
      onFail: () => api.setWaiter(6),
    });
    const user = userEvent.setup();
    await openCardWithOrder();
    const orderLoads = api.calls.orderLoads;

    await confirmClose(user);

    expect(
      await screen.findByText('The order was changed elsewhere at the same time. It has been reloaded; please redo your change.'),
    ).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(api.calls.orderLoads).toBeGreaterThan(orderLoads);
    await waitFor(() => expect(orderField('Waiter')).toHaveTextContent('Petro Hnatiuk'));
    // Still open: the admin can try again.
    expect(orderField('Status')).toHaveTextContent('Open');
    await waitFor(() => expect(closeButton()).toBeEnabled());
  });

  it('disables the order controls while closing is in flight', async () => {
    serve({ withOrder: { lines: [borscht] } });
    let release!: () => void;
    const gate = new Promise<void>((resolve) => {
      release = resolve;
    });
    server.use(
      http.post(apiUrl('/orders/31/close'), async () => {
        await gate;
        return HttpResponse.json(problem(422, 'Business rule violated', 'Nope.').body, { status: 422 });
      }),
    );
    const user = userEvent.setup();
    await openCardWithOrder();

    await confirmClose(user);

    const dialog = screen.getByRole('dialog', { name: 'Close order' });
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Back' })).toBeDisabled());
    expect(changeWaiterButton()).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Remove Borscht' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Increase Borscht' })).toBeDisabled();
    release();
    expect(await screen.findByText('Nope.')).toBeInTheDocument();
  });
});

describe('Changing the waiter', () => {
  async function pickWaiter(user: User, name: string) {
    await user.click(changeWaiterButton());
    const dialog = await screen.findByRole('dialog', { name: 'Change waiter' });
    const select = await within(dialog).findByRole('combobox', { name: /Waiter/ });
    expect(select).toHaveValue('4');
    await user.selectOptions(select, name);
    await user.click(within(dialog).getByRole('button', { name: 'Change waiter' }));
    return dialog;
  }

  it("hands the order to another of the restaurant's waiters and updates the header from the response", async () => {
    const api = serve({ withOrder: {} });
    const user = userEvent.setup();
    const { queryClient } = await openCardWithOrder();
    const orderLoads = api.calls.orderLoads;

    // An empty order can still change hands.
    expect(changeWaiterButton()).toBeEnabled();
    await pickWaiter(user, 'Petro Hnatiuk');

    expect(await screen.findByText('Petro Hnatiuk now serves order #31.')).toBeInTheDocument();
    expect(api.calls.waiterChanges).toEqual([{ waiterId: 6 }]);
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(orderField('Waiter')).toHaveTextContent('Petro Hnatiuk');
    expect(queryClient.getQueryData<{ waiterId: number }>(queryKeys.order(31))?.waiterId).toBe(6);
    // Written from the response, not refetched.
    expect(api.calls.orderLoads).toBe(orderLoads);
  });

  it('starts from the current waiter and refuses to "change" to the same one', async () => {
    const api = serve({ withOrder: {} });
    const user = userEvent.setup();
    await openCardWithOrder();

    await user.click(changeWaiterButton());
    const dialog = await screen.findByRole('dialog', { name: 'Change waiter' });
    expect(await within(dialog).findByRole('combobox', { name: /Waiter/ })).toHaveValue('4');
    await user.click(within(dialog).getByRole('button', { name: 'Change waiter' }));

    expect(await within(dialog).findByText('This waiter already serves the order. Choose another one.')).toBeInTheDocument();
    expect(api.calls.waiterChanges).toEqual([]);
  });

  it("shows a 422 as the server's detail and keeps the dialog open to pick another waiter", async () => {
    const api = serve({ withOrder: {} });
    const detail = "Waiter 6 works at restaurant 2, not at the order's restaurant 1.";
    api.failNext(problem(422, 'Business rule violated', detail));
    const user = userEvent.setup();
    await openCardWithOrder();

    await pickWaiter(user, 'Petro Hnatiuk');

    expect(await screen.findByText(detail)).toBeInTheDocument();
    expect(screen.getByText('Could not change the waiter')).toBeInTheDocument();
    expect(screen.getByRole('dialog', { name: 'Change waiter' })).toBeInTheDocument();
    expect(orderField('Waiter')).toHaveTextContent('Oksana Lysenko');
  });

  it('on a 409 closes the dialog, reloads the order and asks the admin to redo the change', async () => {
    const api = serve({ withOrder: {} });
    api.failNext({
      ...problem(409, 'Concurrency conflict', 'The order was modified by another request.'),
      onFail: () => api.setWaiter(6),
    });
    const user = userEvent.setup();
    await openCardWithOrder();

    await pickWaiter(user, 'Petro Hnatiuk');

    expect(
      await screen.findByText('The order was changed elsewhere at the same time. It has been reloaded; please redo your change.'),
    ).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(orderField('Waiter')).toHaveTextContent('Petro Hnatiuk'));
  });

  it('is not offered on a closed order', async () => {
    serve({ withOrder: { lines: [borscht] } });
    server.use(
      http.get(apiUrl('/reservations/12/order'), () =>
        HttpResponse.json({
          id: 31, reservationId: 12, restaurantId: 1, waiterId: 4, status: 'Closed',
          createdAt: `${TODAY}T12:05:41`, closedAt: `${TODAY}T14:10:00`, items: [borscht],
          subtotal: 371, discountPercent: 0, discountAmount: 0, total: 371,
        }),
      ),
    );
    await openCard();

    await waitFor(() => expect(orderField('Status')).toHaveTextContent('Closed'));
    expect(within(orderSection()).queryByRole('button', { name: 'Change waiter' })).not.toBeInTheDocument();
    expect(within(orderSection()).queryByRole('button', { name: 'Close order' })).not.toBeInTheDocument();
  });
});
