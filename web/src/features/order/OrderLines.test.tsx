import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { apiUrl, server } from '../../test/server';
import { renderApp } from '../../test/render';
import { queryKeys } from '../../api/queryKeys';
import { todayInKyiv } from '../../lib/time';
import { groupMenuByCategory } from './MenuPicker';

const TODAY = todayInKyiv();
const kyiv = { id: 1, name: 'Smak Kyiv', address: 'Sobornyi St, 44, Kyiv', openTime: '10:00:00', closeTime: '23:00:00', closesAfterMidnight: false };
const reservation = {
  id: 12, customerId: 7, customerName: 'Taras Shevchuk', tableId: 3, tableNumber: 5, restaurantId: 1,
  startsAt: `${TODAY}T12:00:00`, endsAt: `${TODAY}T14:00:00`, durationMinutes: 120, guestCount: 4,
  status: 'Confirmed', orderId: 31,
};
const waiters = [{ id: 4, name: 'Oksana Lysenko', restaurantId: 1, position: 'Waiter' }];

type Dish = { id: number; restaurantId: number; name: string; category: string; price: number; isAvailable: boolean };
const menu: Dish[] = [
  { id: 101, restaurantId: 1, name: 'Borscht', category: 'Soups', price: 185.5, isAvailable: true },
  { id: 102, restaurantId: 1, name: 'Chicken broth', category: 'Soups', price: 120, isAvailable: true },
  { id: 201, restaurantId: 1, name: 'Varenyky', category: 'Mains', price: 210, isAvailable: true },
  { id: 301, restaurantId: 1, name: 'Uzvar', category: 'Drinks', price: 45.25, isAvailable: true },
];

type Line = { id: number; menuItemId: number; menuItemName: string; quantity: number; unitPrice: number; lineTotal: number };

/**
 * An in-memory order 31 standing in for the server: it merges a re-added dish into its line, locks unit
 * prices, and works out totals (rounded to kopecks). The UI must only display what it returns.
 * `failNext` answers the next change with an error instead; `onFail` changes the stored order meanwhile.
 */
function serveOrder(options: { discountPercent?: number; lines?: Line[]; status?: 'Open' | 'Closed' } = {}) {
  let lines: Line[] = options.lines ?? [];
  let nextLineId = 500;
  const discountPercent = options.discountPercent ?? 0;
  const status = options.status ?? 'Open';
  const calls = { orderLoads: 0, menuQueries: [] as string[], changes: [] as { method: string; path: string; body?: unknown }[] };
  let failNext: { status: number; body: object; onFail?: () => void } | null = null;

  const round = (v: number) => Math.round(v * 100) / 100;
  const snapshot = () => {
    const subtotal = round(lines.reduce((sum, l) => sum + l.lineTotal, 0));
    const discountAmount = round((subtotal * discountPercent) / 100);
    return {
      id: 31, reservationId: 12, restaurantId: 1, waiterId: 4, status,
      createdAt: `${TODAY}T12:05:41`, closedAt: null, items: lines.map((l) => ({ ...l })),
      subtotal, discountPercent, discountAmount, total: round(subtotal - discountAmount),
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
    http.get(apiUrl('/reservations/12'), () => HttpResponse.json(reservation)),
    http.get(apiUrl('/employees'), () => HttpResponse.json(waiters)),
    http.get(apiUrl('/reservations/12/order'), () => {
      calls.orderLoads += 1;
      return HttpResponse.json(snapshot());
    }),
    http.get(apiUrl('/restaurants/1/menu-items'), ({ request }) => {
      const query = new URL(request.url).searchParams.toString();
      calls.menuQueries.push(query);
      return HttpResponse.json(query === 'isAvailable=true' ? menu : [...menu, { ...menu[0]!, id: 999, name: 'Withdrawn dish', isAvailable: false }]);
    }),
    http.post(apiUrl('/orders/31/items'), async ({ request }) => {
      const body = (await request.json()) as { menuItemId: number; quantity: number };
      calls.changes.push({ method: 'POST', path: '/orders/31/items', body });
      if (failNext) return fail();
      const dish = menu.find((m) => m.id === body.menuItemId)!;
      const existing = lines.find((l) => l.menuItemId === dish.id);
      if (existing) {
        existing.quantity += body.quantity;
        existing.lineTotal = round(existing.quantity * existing.unitPrice);
      } else {
        lines = [...lines, { id: nextLineId++, menuItemId: dish.id, menuItemName: dish.name, quantity: body.quantity, unitPrice: dish.price, lineTotal: round(dish.price * body.quantity) }];
      }
      return HttpResponse.json(snapshot());
    }),
    http.patch(apiUrl('/orders/31/items/:itemId'), async ({ request, params }) => {
      const body = (await request.json()) as { quantity: number };
      calls.changes.push({ method: 'PATCH', path: `/orders/31/items/${String(params.itemId)}`, body });
      if (failNext) return fail();
      const line = lines.find((l) => l.id === Number(params.itemId))!;
      line.quantity = body.quantity;
      line.lineTotal = round(line.quantity * line.unitPrice);
      return HttpResponse.json(snapshot());
    }),
    http.delete(apiUrl('/orders/31/items/:itemId'), ({ params }) => {
      calls.changes.push({ method: 'DELETE', path: `/orders/31/items/${String(params.itemId)}` });
      if (failNext) return fail();
      lines = lines.filter((l) => l.id !== Number(params.itemId));
      return HttpResponse.json(snapshot());
    }),
  );

  return {
    calls,
    failNextChange: (f: { status: number; body: object; onFail?: () => void }) => {
      failNext = f;
    },
    /** Someone else edits the order (e.g. from another device). */
    setLines: (next: Line[]) => {
      lines = next;
    },
  };
}

const line = (over: Partial<Line> & Pick<Line, 'id' | 'menuItemId' | 'menuItemName' | 'quantity' | 'unitPrice'>): Line => ({
  lineTotal: Math.round(over.quantity * over.unitPrice * 100) / 100,
  ...over,
});

type User = ReturnType<typeof userEvent.setup>;

async function openCard() {
  const app = renderApp('/reservations/12');
  await screen.findByRole('heading', { name: 'Reservation #12' });
  await screen.findByRole('group', { name: 'Order totals' });
  return app;
}

const dishInput = () => screen.getByRole('combobox', { name: 'Add a dish' });
const lineRow = (menuItemId: number) => screen.getByTestId(`order-line-${menuItemId}`);
const lineRows = () => within(screen.getByRole('table', { name: 'Order lines' })).getAllByRole('row').slice(1);
const total = (name: 'subtotal' | 'discount' | 'total') => screen.getByTestId(`order-${name}`);

async function addDish(user: User, search: string, name: string) {
  await waitFor(() => expect(dishInput()).toBeEnabled());
  await user.click(dishInput());
  await user.type(dishInput(), search);
  await user.click(await screen.findByRole('option', { name: new RegExp(name) }));
}

/** Waits until no change is in flight and the order isn't reloading. */
const settled = () => waitFor(() => expect(dishInput()).toBeEnabled());

describe('Order lines and totals', () => {
  it('lists dishes from the available menu, grouped by category, searchable, with current prices', async () => {
    const api = serveOrder();
    const user = userEvent.setup();
    await openCard();

    expect(screen.getByTestId('no-order-lines')).toHaveTextContent('No dishes yet.');
    await settled();
    expect(api.calls.menuQueries).toEqual(['isAvailable=true']);

    await user.click(dishInput());
    const listbox = await screen.findByRole('listbox');
    const groups = within(listbox).getAllByRole('group');
    expect(groups.map((g) => g.textContent?.match(/^(Soups|Mains|Drinks)/)?.[0])).toEqual(['Soups', 'Mains', 'Drinks']);
    expect(within(groups[0]!).getAllByRole('option').map((o) => o.textContent)).toEqual([
      'Borscht185.50 UAH',
      'Chicken broth120.00 UAH',
    ]);
    expect(within(listbox).queryByText('Withdrawn dish')).not.toBeInTheDocument();

    await user.type(dishInput(), 'varen');
    const options = await screen.findAllByRole('option');
    expect(options.map((o) => o.textContent)).toEqual(['Varenyky210.00 UAH']);

    await user.clear(dishInput());
    await user.type(dishInput(), 'pizza');
    expect(await screen.findByText('No available dish matches "pizza".')).toBeInTheDocument();
  });

  it('adds dishes, merges a repeated dish into its line, changes quantity and removes a line, showing server totals', async () => {
    const api = serveOrder({ discountPercent: 10 });
    const user = userEvent.setup();
    const { queryClient } = await openCard();
    const loadsAfterOpen = api.calls.orderLoads;

    expect(total('subtotal')).toHaveTextContent('0.00 UAH');
    expect(total('total')).toHaveTextContent('0.00 UAH');

    // Add Borscht, then Varenyky.
    await addDish(user, 'Bor', 'Borscht');
    await waitFor(() => expect(lineRows()).toHaveLength(1));
    expect(within(lineRow(101)).getByTestId('unit-price')).toHaveTextContent('185.50 UAH');
    expect(within(lineRow(101)).getByTestId('line-total')).toHaveTextContent('185.50 UAH');
    expect(screen.getByTestId('locked-prices-note')).toHaveTextContent('Unit prices are locked when a dish is added');
    await addDish(user, 'Var', 'Varenyky');
    await waitFor(() => expect(lineRows()).toHaveLength(2));
    expect(dishInput()).toHaveValue('');

    // Adding Borscht again adds to its line: still one line per dish.
    await addDish(user, 'Bor', 'Borscht');
    await waitFor(() => expect(within(lineRow(101)).getByRole('textbox', { name: 'Quantity of Borscht' })).toHaveValue('2'));
    expect(lineRows()).toHaveLength(2);
    expect(within(lineRow(101)).getByTestId('line-total')).toHaveTextContent('371.00 UAH');
    expect(api.calls.changes.filter((c) => c.method === 'POST').map((c) => c.body)).toEqual([
      { menuItemId: 101, quantity: 1 },
      { menuItemId: 201, quantity: 1 },
      { menuItemId: 101, quantity: 1 },
    ]);
    // 371.00 + 210.00 = 581.00; 10% = 58.10; total 522.90.
    expect(total('subtotal')).toHaveTextContent('581.00 UAH');
    expect(total('discount')).toHaveTextContent('− 58.10 UAH');
    expect(screen.getByText('Discount (10%)')).toBeInTheDocument();
    expect(total('total')).toHaveTextContent('522.90 UAH');

    // + and − on Varenyky.
    await user.click(screen.getByRole('button', { name: 'Increase Varenyky' }));
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Quantity of Varenyky' })).toHaveValue('2'));
    await settled();
    await user.click(screen.getByRole('button', { name: 'Decrease Varenyky' }));
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Quantity of Varenyky' })).toHaveValue('1'));
    expect(screen.getByRole('button', { name: 'Decrease Varenyky' })).toBeDisabled();
    await settled();

    // Typed quantity, sent on Enter.
    const borschtQty = screen.getByRole('textbox', { name: 'Quantity of Borscht' });
    await user.clear(borschtQty);
    await user.type(borschtQty, '12{Enter}');
    await waitFor(() => expect(total('subtotal')).toHaveTextContent('2,436.00 UAH'));
    expect(total('discount')).toHaveTextContent('− 243.60 UAH');
    expect(total('total')).toHaveTextContent('2,192.40 UAH');

    // Remove Varenyky.
    await settled();
    await user.click(screen.getByRole('button', { name: 'Remove Varenyky' }));
    await waitFor(() => expect(lineRows()).toHaveLength(1));
    expect(total('subtotal')).toHaveTextContent('2,226.00 UAH');
    expect(total('total')).toHaveTextContent('2,003.40 UAH');

    expect(api.calls.changes.filter((c) => c.method !== 'POST')).toEqual([
      { method: 'PATCH', path: '/orders/31/items/501', body: { quantity: 2 } },
      { method: 'PATCH', path: '/orders/31/items/501', body: { quantity: 1 } },
      { method: 'PATCH', path: '/orders/31/items/500', body: { quantity: 12 } },
      { method: 'DELETE', path: '/orders/31/items/501' },
    ]);
    // Every change wrote the returned order into the cache: the order was never refetched.
    expect(api.calls.orderLoads).toBe(loadsAfterOpen);
    expect(queryClient.getQueryData<{ total: number }>(queryKeys.order(31))?.total).toBe(2003.4);
  });

  it('shows totals exactly as the server sent them, without recomputing', async () => {
    serveOrder();
    server.use(
      http.get(apiUrl('/reservations/12/order'), () =>
        HttpResponse.json({
          id: 31, reservationId: 12, restaurantId: 1, waiterId: 4, status: 'Open', createdAt: `${TODAY}T12:05:41`, closedAt: null,
          items: [{ id: 1, menuItemId: 101, menuItemName: 'Borscht', quantity: 3, unitPrice: 33.33, lineTotal: 99.99 }],
          // Deliberately not 99.99 − 10%: the UI must not do its own arithmetic.
          subtotal: 99.99, discountPercent: 10, discountAmount: 10, total: 89.99,
        }),
      ),
    );
    await openCard();

    expect(total('subtotal')).toHaveTextContent('99.99 UAH');
    expect(total('discount')).toHaveTextContent('− 10.00 UAH');
    expect(total('total')).toHaveTextContent('89.99 UAH');
    expect(within(lineRow(101)).getByTestId('unit-price')).toHaveTextContent('33.33 UAH');
  });

  it('keeps quantities within 1–1000 for buttons and typed values', async () => {
    const api = serveOrder({
      lines: [
        line({ id: 1, menuItemId: 101, menuItemName: 'Borscht', quantity: 1000, unitPrice: 185.5 }),
        line({ id: 2, menuItemId: 301, menuItemName: 'Uzvar', quantity: 1, unitPrice: 45.25 }),
      ],
    });
    const user = userEvent.setup();
    await openCard();
    await settled();

    expect(screen.getByRole('button', { name: 'Increase Borscht' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Decrease Borscht' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Decrease Uzvar' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Increase Uzvar' })).toBeEnabled();

    const uzvar = screen.getByRole('textbox', { name: 'Quantity of Uzvar' });
    for (const typed of ['0', '1001']) {
      await user.clear(uzvar);
      await user.type(uzvar, `${typed}{Enter}`);
      expect(await screen.findByText('Enter a whole number from 1 to 1000.')).toBeInTheDocument();
    }
    // Minus signs and decimal points can't be typed at all.
    await user.clear(uzvar);
    await user.type(uzvar, '-2.5');
    expect(uzvar).toHaveValue('25');

    // Leaving the field with an invalid value restores the saved quantity.
    await user.clear(uzvar);
    await user.type(uzvar, '0');
    await user.tab();
    expect(uzvar).toHaveValue('1');
    expect(screen.queryByText('Enter a whole number from 1 to 1000.')).not.toBeInTheDocument();
    expect(api.calls.changes).toEqual([]);
  });

  it('on a 409 reloads the order and asks the admin to redo the change', async () => {
    const api = serveOrder({ lines: [line({ id: 1, menuItemId: 101, menuItemName: 'Borscht', quantity: 2, unitPrice: 185.5 })] });
    const user = userEvent.setup();
    await openCard();
    await settled();
    const loadsBefore = api.calls.orderLoads;

    // Meanwhile someone else added Uzvar and set Borscht to 3.
    api.failNextChange({
      status: 409,
      body: { status: 409, title: 'Concurrency conflict', detail: 'The order was modified by another request.' },
      onFail: () =>
        api.setLines([
          line({ id: 1, menuItemId: 101, menuItemName: 'Borscht', quantity: 3, unitPrice: 185.5 }),
          line({ id: 2, menuItemId: 301, menuItemName: 'Uzvar', quantity: 1, unitPrice: 45.25 }),
        ]),
    });
    await user.click(screen.getByRole('button', { name: 'Increase Borscht' }));

    expect(
      await screen.findByText('The order was changed elsewhere at the same time. It has been reloaded; please redo your change.'),
    ).toBeInTheDocument();
    expect(screen.getByText('Could not change the quantity')).toBeInTheDocument();
    await waitFor(() => expect(api.calls.orderLoads).toBeGreaterThan(loadsBefore));
    await waitFor(() => expect(lineRows()).toHaveLength(2));
    expect(screen.getByRole('textbox', { name: 'Quantity of Borscht' })).toHaveValue('3');
    expect(total('subtotal')).toHaveTextContent('601.75 UAH');

    // Redoing the change works against the reloaded order.
    await settled();
    await user.click(screen.getByRole('button', { name: 'Increase Borscht' }));
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Quantity of Borscht' })).toHaveValue('4'));
    expect(api.calls.changes.at(-1)).toEqual({ method: 'PATCH', path: '/orders/31/items/1', body: { quantity: 4 } });
  });

  it("shows a 422 as the server's detail, leaves the lines as they were and reloads the menu", async () => {
    const api = serveOrder({ lines: [line({ id: 1, menuItemId: 101, menuItemName: 'Borscht', quantity: 1, unitPrice: 185.5 })] });
    const user = userEvent.setup();
    await openCard();
    await settled();
    const menuLoads = api.calls.menuQueries.length;

    const detail = 'Menu item 201 (Varenyky) is not available.';
    api.failNextChange({ status: 422, body: { status: 422, title: 'Business rule violated', detail } });
    await addDish(user, 'Var', 'Varenyky');

    expect(await screen.findByText(detail)).toBeInTheDocument();
    expect(screen.getByText('Could not add the dish')).toBeInTheDocument();
    await settled();
    expect(lineRows()).toHaveLength(1);
    expect(total('subtotal')).toHaveTextContent('185.50 UAH');
    await waitFor(() => expect(api.calls.menuQueries.length).toBeGreaterThan(menuLoads));
  });

  it('disables every control while a change is in flight', async () => {
    serveOrder({ lines: [line({ id: 1, menuItemId: 101, menuItemName: 'Borscht', quantity: 1, unitPrice: 185.5 })] });
    let release!: () => void;
    const gate = new Promise<void>((resolve) => (release = resolve));
    server.use(
      http.patch(apiUrl('/orders/31/items/1'), async () => {
        await gate;
        return HttpResponse.json({
          id: 31, reservationId: 12, restaurantId: 1, waiterId: 4, status: 'Open', createdAt: `${TODAY}T12:05:41`, closedAt: null,
          items: [{ id: 1, menuItemId: 101, menuItemName: 'Borscht', quantity: 2, unitPrice: 185.5, lineTotal: 371 }],
          subtotal: 371, discountPercent: 0, discountAmount: 0, total: 371,
        });
      }),
    );
    const user = userEvent.setup();
    await openCard();
    await settled();

    await user.click(screen.getByRole('button', { name: 'Increase Borscht' }));

    expect(await screen.findByLabelText('Saving the order')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Increase Borscht' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Remove Borscht' })).toBeDisabled();
    expect(screen.getByRole('textbox', { name: 'Quantity of Borscht' })).toBeDisabled();
    expect(dishInput()).toBeDisabled();

    release();
    await settled();
    expect(screen.getByRole('textbox', { name: 'Quantity of Borscht' })).toHaveValue('2');
    expect(screen.getByRole('button', { name: 'Increase Borscht' })).toBeEnabled();
    expect(screen.queryByLabelText('Saving the order')).not.toBeInTheDocument();
  });

  it('shows the lines of a closed order read-only', async () => {
    serveOrder({ status: 'Closed', lines: [line({ id: 1, menuItemId: 101, menuItemName: 'Borscht', quantity: 2, unitPrice: 185.5 })] });
    await openCard();

    expect(within(lineRow(101)).getByText('2')).toBeInTheDocument();
    expect(screen.queryByRole('textbox', { name: 'Quantity of Borscht' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Borscht/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Add a dish' })).not.toBeInTheDocument();
    expect(total('total')).toHaveTextContent('371.00 UAH');
  });
});

describe('groupMenuByCategory', () => {
  it("keeps the server's order of categories and dishes", () => {
    expect(groupMenuByCategory(menu)).toEqual([
      { group: 'Soups', items: [{ value: '101', label: 'Borscht' }, { value: '102', label: 'Chicken broth' }] },
      { group: 'Mains', items: [{ value: '201', label: 'Varenyky' }] },
      { group: 'Drinks', items: [{ value: '301', label: 'Uzvar' }] },
    ]);
  });
});
