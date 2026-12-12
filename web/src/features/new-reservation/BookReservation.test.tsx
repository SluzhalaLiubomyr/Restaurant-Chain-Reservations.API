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
const olena = { id: 7, name: 'Olena Kovalenko', phone: '+380501112233' };
const olenaToo = { id: 8, name: 'Olena Bondar', phone: '+380679998877' };

const created = (body: Record<string, unknown>) => ({
  id: 41, customerId: body.customerId, customerName: 'Olena Kovalenko', tableId: body.tableId, tableNumber: 4,
  restaurantId: 2, startsAt: body.startsAt, endsAt: '2026-12-12T21:30:00', durationMinutes: body.durationMinutes,
  guestCount: body.guestCount, status: 'Created', orderId: null,
});

type Options = {
  tables?: () => unknown[];
  customers?: (search: string) => unknown[];
  book?: (body: Record<string, unknown>) => Response | Promise<Response>;
};

/** Serves restaurants, availability, customer search and booking, and records what was requested. */
function serve({ tables = () => [table(11, 2, 2), table(12, 4, 4)], customers = () => [olena, olenaToo], book }: Options = {}) {
  const log = { availability: [] as URLSearchParams[], customerSearches: [] as string[], bookings: [] as Record<string, unknown>[] };
  server.use(
    http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
    http.get(apiUrl('/restaurants/2'), () => HttpResponse.json(lviv)),
    http.get(apiUrl('/reservations'), () => HttpResponse.json({ items: [], page: 1, pageSize: 20, totalCount: 0 })),
    http.get(apiUrl('/restaurants/:id/available-tables'), ({ request }) => {
      log.availability.push(new URL(request.url).searchParams);
      return HttpResponse.json(tables());
    }),
    http.get(apiUrl('/customers'), ({ request }) => {
      const query = new URL(request.url).searchParams;
      const search = query.get('Search') ?? '';
      log.customerSearches.push(search);
      const items = customers(search);
      return HttpResponse.json({ items, page: 1, pageSize: Number(query.get('PageSize')), totalCount: items.length });
    }),
    http.post(apiUrl('/reservations'), async ({ request }) => {
      const body = (await request.json()) as Record<string, unknown>;
      log.bookings.push(body);
      return book ? book(body) : HttpResponse.json(created(body), { status: 201 });
    }),
    http.get(apiUrl('/reservations/41'), () =>
      HttpResponse.json(created(log.bookings.at(-1) ?? { customerId: 7, tableId: 12, startsAt: '2026-12-12T19:30:00', durationMinutes: 120, guestCount: 3 })),
    ),
  );
  return log;
}

type User = ReturnType<typeof userEvent.setup>;
const location = () => screen.getByTestId('location').textContent;
const timeSelect = () => screen.getByRole('combobox', { name: /Start time/ }) as HTMLSelectElement;
const guestsInputs = () => screen.getAllByRole('textbox', { name: /^Guests/ });
/** The guest input of step two (step one has its own). */
const bookingGuests = () => guestsInputs()[1]!;
const customerInput = () => screen.getByRole('combobox', { name: 'Customer' });
const summary = () => screen.getByRole('table', { name: 'Booking summary' });

/** Opens the form, searches 19:30 for 3 guests on 12 December and waits for the free tables. */
async function searchTables(route = '/restaurants/2/reservations/new?date=2026-12-12') {
  const user = userEvent.setup();
  const app = renderApp(route);
  await screen.findByRole('heading', { name: '1. Find a free table' });
  await user.selectOptions(timeSelect(), screen.getByRole('option', { name: '19:30' }));
  await user.clear(guestsInputs()[0]!);
  await user.type(guestsInputs()[0]!, '3');
  await user.click(screen.getByRole('button', { name: 'Find free tables' }));
  await screen.findByRole('table', { name: 'Free tables' });
  return { user, ...app };
}

async function pickCustomer(user: User, text: string, name: string) {
  await user.type(customerInput(), text);
  await user.click(await screen.findByRole('option', { name: new RegExp(name) }, { timeout: 2000 }));
  await screen.findByTestId('chosen-customer');
}

describe('New reservation: booking', () => {
  beforeEach(() => {
    // 2026-12-10 12:00 UTC = 14:00 in Kyiv.
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-10T12:00:00Z'));
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('books a chosen table for a found customer and opens the new card', async () => {
    const log = serve();
    const { user, queryClient } = await searchTables();
    const invalidate = vi.spyOn(queryClient, 'invalidateQueries');

    expect(screen.queryByRole('heading', { name: '2. Customer and guests' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Choose table 4' }));
    expect(screen.getByRole('button', { name: 'Choose table 4' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('heading', { name: '2. Customer and guests' })).toBeInTheDocument();
    expect(bookingGuests()).toHaveValue('3');
    expect(screen.getByText('Table 4 seats up to 4')).toBeInTheDocument();

    // Typing quickly sends one debounced search, and the results show name and phone.
    await user.type(customerInput(), 'Olena');
    const option = await screen.findByRole('option', { name: /Olena Kovalenko/ }, { timeout: 2000 });
    expect(option).toHaveTextContent('+380501112233');
    expect(screen.getByRole('option', { name: /Olena Bondar/ })).toHaveTextContent('+380679998877');
    expect(log.customerSearches).toEqual(['Olena']);
    await user.click(option);

    expect(screen.getByTestId('chosen-customer')).toHaveTextContent('Olena Kovalenko+380501112233');

    // The summary shows everything before booking.
    expect(within(summary()).getByTestId('summary-restaurant')).toHaveTextContent('Smak Lviv · Hrushevskoho St, 8, Lviv');
    expect(within(summary()).getByTestId('summary-table')).toHaveTextContent('Table 4 (4 seats)');
    expect(within(summary()).getByTestId('summary-date')).toHaveTextContent('Saturday 12 December 2026');
    expect(within(summary()).getByTestId('summary-time')).toHaveTextContent('19:30');
    expect(within(summary()).getByTestId('summary-duration')).toHaveTextContent('2h');
    expect(within(summary()).getByTestId('summary-guests')).toHaveTextContent('3');
    expect(within(summary()).getByTestId('summary-customer')).toHaveTextContent('Olena Kovalenko, +380501112233');

    await user.click(screen.getByRole('button', { name: 'Book reservation' }));

    await waitFor(() => expect(location()).toBe('/reservations/41'));
    expect(await screen.findByText('Reservation booked: table 4 for Olena Kovalenko.')).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Reservation #41' })).toBeInTheDocument();
    expect(log.bookings).toEqual([
      { customerId: 7, tableId: 12, startsAt: '2026-12-12T19:30:00', durationMinutes: 120, guestCount: 3 },
    ]);
    expect(invalidate).toHaveBeenCalledWith({ queryKey: queryKeys.reservationLists() });
  });

  it('searches customers by phone prefix', async () => {
    const log = serve({ customers: (search) => (search.startsWith('+38050') ? [olena] : []) });
    const { user } = await searchTables();
    await user.click(screen.getByRole('button', { name: 'Choose table 4' }));

    await pickCustomer(user, '+38050', 'Olena Kovalenko');

    expect(log.customerSearches).toEqual(['+38050']);
  });

  it('tells the admin the customer must exist first when nobody matches', async () => {
    const log = serve({ customers: () => [] });
    const { user } = await searchTables();
    await user.click(screen.getByRole('button', { name: 'Choose table 4' }));

    await user.type(customerInput(), 'O');
    expect(await screen.findByText(/Type at least 2 characters/)).toBeInTheDocument();

    await user.type(customerInput(), 'xana');
    expect(
      await screen.findByText(/No customer matches "Oxana"\. The customer must exist before they can be booked/, undefined, { timeout: 2000 }),
    ).toBeInTheDocument();
    expect(log.customerSearches).toEqual(['Oxana']);
    expect(screen.queryByRole('heading', { name: '3. Check and book' })).not.toBeInTheDocument();
  });

  it('caps the guest count at the chosen table seats', async () => {
    serve();
    const { user } = await searchTables();
    await user.click(screen.getByRole('button', { name: 'Choose table 4' }));

    await user.clear(bookingGuests());
    await user.type(bookingGuests(), '9');
    expect(bookingGuests()).not.toHaveValue('9');
    await user.clear(bookingGuests());
    await user.type(bookingGuests(), '4');
    expect(bookingGuests()).toHaveValue('4');

    // A smaller table starts from its own seats.
    await user.click(screen.getByRole('button', { name: 'Choose table 2' }));
    expect(screen.getByText('Table 2 seats up to 2')).toBeInTheDocument();
    expect(bookingGuests()).toHaveValue('2');
  });

  it('keeps the customer when the search changes, and hides the booking steps until a table is chosen again', async () => {
    serve();
    const { user } = await searchTables();
    await user.click(screen.getByRole('button', { name: 'Choose table 4' }));
    await pickCustomer(user, 'Olena', 'Olena Kovalenko');

    await user.selectOptions(timeSelect(), screen.getByRole('option', { name: '20:00' }));
    expect(screen.queryByRole('heading', { name: '2. Customer and guests' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Find free tables' }));
    await user.click(await screen.findByRole('button', { name: 'Choose table 4' }));
    expect(screen.getByTestId('chosen-customer')).toHaveTextContent('Olena Kovalenko');
    expect(within(summary()).getByTestId('summary-time')).toHaveTextContent('20:00');
  });

  it('on a 409 says the table was just taken and refreshes availability without losing the inputs', async () => {
    let free = [table(11, 2, 2), table(12, 4, 4), table(13, 6, 6)];
    const log = serve({
      tables: () => free,
      book: (body) =>
        body.tableId === 12
          ? HttpResponse.json({ status: 409, title: 'Concurrency conflict', detail: 'The data was changed by another request.' }, { status: 409 })
          : HttpResponse.json(created(body), { status: 201 }),
    });
    const { user } = await searchTables();
    await user.click(screen.getByRole('button', { name: 'Choose table 4' }));
    await pickCustomer(user, 'Olena', 'Olena Kovalenko');

    free = [table(11, 2, 2), table(13, 6, 6)];
    await user.click(screen.getByRole('button', { name: 'Book reservation' }));

    expect(
      await screen.findByText('Table 4 was just taken by another booking. Free tables have been refreshed; pick another one.'),
    ).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText('Table 4')).not.toBeInTheDocument());
    expect(log.availability).toHaveLength(2);
    expect(location()).toBe('/restaurants/2/reservations/new?date=2026-12-12');
    expect(screen.queryByRole('heading', { name: '2. Customer and guests' })).not.toBeInTheDocument();
    // The search inputs are kept.
    expect(timeSelect()).toHaveDisplayValue('19:30');
    expect(guestsInputs()[0]).toHaveValue('3');

    // Pick another table: the customer is still chosen, so booking is one click away.
    await user.click(screen.getByRole('button', { name: 'Choose table 6' }));
    expect(screen.getByTestId('chosen-customer')).toHaveTextContent('Olena Kovalenko');
    await user.click(screen.getByRole('button', { name: 'Book reservation' }));

    await waitFor(() => expect(location()).toBe('/reservations/41'));
    expect(log.bookings.map((b) => b.tableId)).toEqual([12, 13]);
  });

  it('shows a 422 detail as is and stays on the form', async () => {
    const detail = 'The visit must end by the restaurant\'s closing time.';
    serve({ book: () => HttpResponse.json({ status: 422, title: 'Business rule violated', detail }, { status: 422 }) });
    const { user } = await searchTables();
    await user.click(screen.getByRole('button', { name: 'Choose table 4' }));
    await pickCustomer(user, 'Olena', 'Olena Kovalenko');

    await user.click(screen.getByRole('button', { name: 'Book reservation' }));

    expect(await screen.findByText(detail)).toBeInTheDocument();
    expect(screen.getByText('Could not book the reservation')).toBeInTheDocument();
    expect(location()).toBe('/restaurants/2/reservations/new?date=2026-12-12');
    expect(screen.getByRole('button', { name: 'Book reservation' })).toBeEnabled();
  });

  it('shows 400 field errors next to their inputs and the rest in a notification', async () => {
    serve({
      book: () =>
        HttpResponse.json(
          {
            status: 400,
            title: 'One or more validation errors occurred.',
            errors: { GuestCount: ['Guest count must be at least 1.'], StartsAt: ['Start must be on a 15-minute boundary.'] },
          },
          { status: 400 },
        ),
    });
    const { user } = await searchTables();
    await user.click(screen.getByRole('button', { name: 'Choose table 4' }));
    await pickCustomer(user, 'Olena', 'Olena Kovalenko');

    await user.click(screen.getByRole('button', { name: 'Book reservation' }));

    const guestError = await screen.findByText('Guest count must be at least 1.');
    expect(bookingGuests()).toHaveAttribute('aria-describedby', expect.stringContaining(guestError.id));
    expect(screen.getByText('Start must be on a 15-minute boundary.')).toBeInTheDocument();

    // Editing the field clears the stale error.
    await user.clear(bookingGuests());
    await user.type(bookingGuests(), '2');
    expect(screen.queryByText('Guest count must be at least 1.')).not.toBeInTheDocument();
  });

  it('prevents a double submit while booking', async () => {
    let release!: () => void;
    const log = serve({
      book: (body) =>
        new Promise<Response>((resolve) => {
          release = () => resolve(HttpResponse.json(created(body), { status: 201 }));
        }),
    });
    const { user } = await searchTables();
    await user.click(screen.getByRole('button', { name: 'Choose table 4' }));
    await pickCustomer(user, 'Olena', 'Olena Kovalenko');

    const book = screen.getByRole('button', { name: 'Book reservation' });
    await user.click(book);
    await waitFor(() => expect(book).toHaveAttribute('data-loading', 'true'));
    await user.click(book);
    expect(log.bookings).toHaveLength(1);

    release();
    await waitFor(() => expect(location()).toBe('/reservations/41'));
    expect(log.bookings).toHaveLength(1);
  });
});
