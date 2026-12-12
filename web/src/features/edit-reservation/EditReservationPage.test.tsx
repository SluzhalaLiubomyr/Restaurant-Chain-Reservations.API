import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { apiUrl, server } from '../../test/server';
import { renderApp } from '../../test/render';
import { queryKeys } from '../../api/queryKeys';

const lviv = { id: 2, name: 'Smak Lviv', address: 'Hrushevskoho St, 8, Lviv', openTime: '10:00:00', closeTime: '22:00:00', closesAfterMidnight: false };
const kyiv = { id: 1, name: 'Smak Kyiv', address: 'Sobornyi St, 44, Kyiv', openTime: '18:00:00', closeTime: '02:00:00', closesAfterMidnight: true };

const table = (id: number, number: number, seats: number) => ({ id, restaurantId: 2, number, seats });
/** Reservation 12's own table (id 3, number 5) and two others. */
const freeTables = () => [table(3, 5, 4), table(11, 2, 2), table(12, 7, 6)];

type Status = 'Created' | 'Confirmed' | 'Completed' | 'Cancelled' | 'NoShow';
type ReservationJson = ReturnType<typeof reservation>;
const reservation = (over: Partial<{ status: Status; restaurantId: number; startsAt: string; endsAt: string; durationMinutes: number; orderId: number | null }> = {}) => ({
  id: 12, customerId: 7, customerName: 'Taras Shevchuk', tableId: 3, tableNumber: 5, restaurantId: 2,
  startsAt: '2026-12-12T19:00:00', endsAt: '2026-12-12T21:00:00', durationMinutes: 120, guestCount: 3,
  status: 'Confirmed' as Status, orderId: null as number | null,
  ...over,
});

const tablesById: Record<number, number> = { 3: 5, 11: 2, 12: 7 };

type Options = {
  initial?: ReservationJson;
  tables?: () => unknown[];
  save?: (body: Record<string, unknown>) => Response | undefined;
};

/** Serves reservation 12, both restaurants, availability and PUT, and records what was requested. */
function serve({ initial = reservation(), tables = freeTables, save }: Options = {}) {
  let current = initial;
  const log = { availability: [] as URLSearchParams[], saves: [] as Record<string, unknown>[] };
  server.use(
    http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
    http.get(apiUrl('/restaurants/2'), () => HttpResponse.json(lviv)),
    http.get(apiUrl('/reservations/12'), () => HttpResponse.json(current)),
    http.get(apiUrl('/restaurants/:id/available-tables'), ({ request }) => {
      log.availability.push(new URL(request.url).searchParams);
      return HttpResponse.json(tables());
    }),
    http.put(apiUrl('/reservations/12'), async ({ request }) => {
      const body = (await request.json()) as Record<string, unknown>;
      log.saves.push(body);
      const failure = save?.(body);
      if (failure) return failure;
      const startsAt = body.startsAt as string;
      const end = new Date(`${startsAt}Z`);
      end.setUTCMinutes(end.getUTCMinutes() + (body.durationMinutes as number));
      current = {
        ...current,
        tableId: body.tableId as number,
        tableNumber: tablesById[body.tableId as number]!,
        startsAt,
        endsAt: end.toISOString().slice(0, 19),
        durationMinutes: body.durationMinutes as number,
        guestCount: body.guestCount as number,
      };
      return HttpResponse.json(current);
    }),
  );
  return log;
}

const location = () => screen.getByTestId('location').textContent;
const timeSelect = () => screen.getByRole('combobox', { name: /Start time/ }) as HTMLSelectElement;
const guestsInputs = () => screen.getAllByRole('textbox', { name: /^Guests/ });
const saveButton = () => screen.getByRole('button', { name: 'Save changes' });

async function openEdit(route = '/reservations/12/edit') {
  const user = userEvent.setup();
  const app = renderApp(route);
  await screen.findByRole('heading', { name: 'Edit reservation #12' });
  return { user, ...app };
}

async function findTables(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole('button', { name: 'Find free tables' }));
  await screen.findByRole('table', { name: 'Free tables' });
}

describe('Edit a reservation', () => {
  beforeEach(() => {
    // 2026-12-10 12:00 UTC = 14:00 in Kyiv.
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-10T12:00:00Z'));
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('opens from the card, pre-filled from the reservation', async () => {
    serve();
    const user = userEvent.setup();
    renderApp('/reservations/12');
    await screen.findByRole('heading', { name: 'Reservation #12' });

    const toolbar = screen.getByRole('toolbar', { name: 'Reservation actions' });
    await user.click(within(toolbar).getByRole('link', { name: 'Edit' }));

    expect(await screen.findByRole('heading', { name: 'Edit reservation #12' })).toBeInTheDocument();
    expect(location()).toBe('/reservations/12/edit');
    const current = screen.getByRole('table', { name: 'Current booking' });
    expect(within(current).getByTestId('current-table')).toHaveTextContent('Table 5');
    expect(within(current).getByTestId('current-time')).toHaveTextContent('19:00–21:00');
    expect(screen.getByRole('button', { name: 'Date' })).toHaveTextContent('Sat 12 Dec 2026');
    expect(timeSelect().selectedOptions[0]).toHaveTextContent('19:00');
    expect(screen.getByRole('radio', { name: '2h' })).toBeChecked();
    expect(guestsInputs()[0]).toHaveValue('3');
  });

  it('pre-fills a custom duration and an after-midnight start of an overnight restaurant', async () => {
    serve({ initial: reservation({ restaurantId: 1, startsAt: '2026-12-12T00:30:00', endsAt: '2026-12-12T01:15:00', durationMinutes: 45 }) });
    await openEdit();

    // 00:30 on the 12th belongs to the evening of the 11th.
    expect(screen.getByRole('button', { name: 'Date' })).toHaveTextContent('Fri 11 Dec 2026');
    expect(timeSelect().selectedOptions[0]).toHaveTextContent('00:30 (after midnight)');
    expect(screen.getByRole('radio', { name: 'Custom' })).toBeChecked();
    expect(screen.getByRole('textbox', { name: 'Custom duration in minutes' })).toHaveValue('45');
  });

  it('searches without the reservation\'s own slot, saves the changes and returns to the updated card', async () => {
    const log = serve();
    const { user, queryClient } = await openEdit();
    const invalidate = vi.spyOn(queryClient, 'invalidateQueries');

    await user.selectOptions(timeSelect(), screen.getByRole('option', { name: '19:30' }));
    await findTables(user);

    const query = log.availability[0]!;
    expect([query.get('Date'), query.get('Time'), query.get('Duration'), query.get('Guests'), query.get('ExcludeReservationId')]).toEqual([
      '2026-12-12', '19:30', '120', '3', '12',
    ]);

    await user.click(screen.getByRole('button', { name: 'Choose table 7' }));
    expect(screen.getByText('Table 7 seats up to 6')).toBeInTheDocument();
    await user.clear(guestsInputs()[1]!);
    await user.type(guestsInputs()[1]!, '5');

    const changes = screen.getByRole('table', { name: 'Changes' });
    expect(within(changes).getByTestId('after-table')).toHaveTextContent('Table 7 (6 seats)');
    expect(within(changes).getByTestId('after-time')).toHaveTextContent('19:30');
    expect(within(changes).getByTestId('after-guests')).toHaveTextContent('5');

    await user.click(saveButton());

    await waitFor(() => expect(location()).toBe('/reservations/12'));
    expect(await screen.findByText('Reservation updated: table 7, Saturday 12 December 2026 at 19:30.')).toBeInTheDocument();
    expect(log.saves).toEqual([{ tableId: 12, startsAt: '2026-12-12T19:30:00', durationMinutes: 120, guestCount: 5 }]);
    expect(await screen.findByTestId('field-table')).toHaveTextContent('#7');
    expect(screen.getByTestId('field-guests')).toHaveTextContent('5');
    expect(screen.getByTestId('field-time')).toHaveTextContent('19:30–21:30');
    expect(invalidate).toHaveBeenCalledWith({ queryKey: queryKeys.reservationLists() });
  });

  it('can keep the table and change only the guests, but not save nothing', async () => {
    const log = serve();
    const { user } = await openEdit();
    await findTables(user);

    await user.click(screen.getByRole('button', { name: 'Choose table 5' }));
    expect(screen.getByTestId('no-changes')).toBeInTheDocument();
    expect(saveButton()).toBeDisabled();

    await user.clear(guestsInputs()[1]!);
    await user.type(guestsInputs()[1]!, '2');
    expect(screen.queryByTestId('no-changes')).not.toBeInTheDocument();
    await user.click(saveButton());

    await waitFor(() => expect(location()).toBe('/reservations/12'));
    expect(log.saves).toEqual([{ tableId: 3, startsAt: '2026-12-12T19:00:00', durationMinutes: 120, guestCount: 2 }]);
  });

  it('on a 409 says the table was just taken and refreshes availability without losing the inputs', async () => {
    const log = serve({
      save: () =>
        HttpResponse.json({ status: 409, title: 'Concurrency conflict', detail: 'The data was changed by another request.' }, { status: 409 }),
    });
    const { user } = await openEdit();
    await user.selectOptions(timeSelect(), screen.getByRole('option', { name: '20:00' }));
    await findTables(user);
    await user.click(screen.getByRole('button', { name: 'Choose table 7' }));

    await user.click(saveButton());

    expect(await screen.findByText(/Table 7 was just taken by another booking/)).toBeInTheDocument();
    await waitFor(() => expect(log.availability).toHaveLength(2));
    expect(screen.queryByRole('button', { name: 'Save changes' })).not.toBeInTheDocument();
    expect(timeSelect().selectedOptions[0]).toHaveTextContent('20:00');
    expect(location()).toBe('/reservations/12/edit');
  });

  it('shows a 422 detail as is and stays on the form', async () => {
    const detail = 'The visit must fit inside the opening hours (10:00–22:00).';
    serve({ save: () => HttpResponse.json({ status: 422, title: 'Business rule violated', detail }, { status: 422 }) });
    const { user } = await openEdit();
    await findTables(user);
    await user.click(screen.getByRole('button', { name: 'Choose table 7' }));

    await user.click(saveButton());

    expect(await screen.findByText(detail)).toBeInTheDocument();
    expect(location()).toBe('/reservations/12/edit');
  });

  it('shows a 400 guest-count error next to the guests', async () => {
    serve({
      save: () =>
        HttpResponse.json(
          { status: 400, title: 'One or more validation errors occurred.', errors: { GuestCount: ['Too many guests.'] } },
          { status: 400 },
        ),
    });
    const { user } = await openEdit();
    await findTables(user);
    await user.click(screen.getByRole('button', { name: 'Choose table 7' }));

    await user.click(saveButton());

    expect(await screen.findByText('Too many guests.')).toBeInTheDocument();
    expect(guestsInputs()[1]).toHaveAttribute('aria-invalid', 'true');
  });

  it.each([
    ['a final status', reservation({ status: 'Completed' })],
    ['an order', reservation({ orderId: 31 })],
    ['a start that has passed', reservation({ startsAt: '2026-12-10T13:00:00', endsAt: '2026-12-10T15:00:00' })],
  ])('neither offers Edit on the card nor opens the form for a reservation with %s', async (_, r) => {
    serve({ initial: r });
    renderApp('/reservations/12');
    await screen.findByRole('heading', { name: 'Reservation #12' });
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
  });

  it('says a reservation can no longer be edited when opened directly', async () => {
    serve({ initial: reservation({ status: 'Cancelled' }) });
    await openEdit();

    expect(screen.getByTestId('not-editable')).toHaveTextContent('This reservation can no longer be edited');
    expect(screen.queryByRole('button', { name: 'Find free tables' })).not.toBeInTheDocument();
  });

  it('shows not found for an unknown reservation', async () => {
    server.use(
      http.get(apiUrl('/reservations/99'), () => HttpResponse.json({ status: 404, title: 'Not Found' }, { status: 404 })),
    );
    renderApp('/reservations/99/edit');

    expect(await screen.findByRole('heading', { name: 'Reservation not found' })).toBeInTheDocument();
  });
});
