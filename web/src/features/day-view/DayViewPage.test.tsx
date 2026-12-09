import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { apiUrl, server } from '../../test/server';
import { renderApp } from '../../test/render';

const lviv = { id: 2, name: 'Smak Lviv', address: 'Hrushevskoho St, 8, Lviv', openTime: '10:00:00', closeTime: '22:00:00', closesAfterMidnight: false };
const kyiv = { id: 1, name: 'Smak Kyiv', address: 'Sobornyi St, 44, Kyiv', openTime: '18:00:00', closeTime: '02:00:00', closesAfterMidnight: true };

const row = (over: Partial<Record<string, unknown>>) => ({
  id: 1, restaurantId: 1, customerId: 1, customerName: 'Olena Kovalenko', tableId: 1, tableNumber: 1,
  startsAt: '2026-12-10T18:00:00', endsAt: '2026-12-10T20:00:00', durationMinutes: 120, guestCount: 2, status: 'Created', orderId: null,
  ...over,
});

const dayRows = [
  row({ id: 11, customerName: 'Olena Kovalenko', tableNumber: 3, startsAt: '2026-12-10T18:00:00', endsAt: '2026-12-10T19:30:00', durationMinutes: 90, guestCount: 2, status: 'Created' }),
  row({ id: 12, customerName: 'Taras Shevchuk', tableNumber: 1, startsAt: '2026-12-10T19:00:00', endsAt: '2026-12-10T21:00:00', durationMinutes: 120, guestCount: 4, status: 'Confirmed' }),
  row({ id: 13, customerName: 'Iryna Bondar', tableNumber: 5, startsAt: '2026-12-10T20:00:00', endsAt: '2026-12-10T21:00:00', durationMinutes: 60, guestCount: 1, status: 'Completed' }),
  row({ id: 14, customerName: 'Andrii Melnyk', tableNumber: 2, startsAt: '2026-12-10T21:15:00', endsAt: '2026-12-10T23:15:00', durationMinutes: 120, guestCount: 3, status: 'Cancelled' }),
  row({ id: 15, customerName: 'Mariia Tkachenko', tableNumber: 4, startsAt: '2026-12-10T23:30:00', endsAt: '2026-12-11T01:30:00', durationMinutes: 120, guestCount: 6, status: 'NoShow' }),
];

const paged = (items: unknown[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length });

/** Serves restaurant 1 and records every reservations query, answering with `rowsFor(date)`. */
function serveKyiv(rowsFor: (date: string | null) => unknown[] = () => []) {
  const requests: URLSearchParams[] = [];
  server.use(
    http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
    http.get(apiUrl('/restaurants/2'), () => HttpResponse.json(lviv)),
    http.get(apiUrl('/reservations'), ({ request }) => {
      const query = new URL(request.url).searchParams;
      requests.push(query);
      return HttpResponse.json(paged(rowsFor(query.get('Date'))));
    }),
  );
  return requests;
}

const location = () => screen.getByTestId('location').textContent;

describe('Day view', () => {
  beforeEach(() => {
    // 2026-12-09 22:30 UTC: already 10 December (00:30) in Kyiv, still 9 December in the
    // test's browser zone (America/Los_Angeles, 14:30) and in UTC. Only Date is faked.
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-09T22:30:00Z'));
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('opens on today in Europe/Kyiv when the URL has no date, whatever the browser zone', async () => {
    const requests = serveKyiv();
    renderApp('/restaurants/1/day');

    expect(await screen.findByRole('heading', { name: /Thursday 10 December 2026/ })).toBeInTheDocument();
    await screen.findByText('No reservations on this day.');
    expect(requests).toHaveLength(1);
    expect(requests[0]!.get('RestaurantId')).toBe('1');
    expect(requests[0]!.get('Date')).toBe('2026-12-10');
    expect(screen.getByRole('button', { name: 'Today' })).toBeDisabled();
  });

  it('shows the restaurant with its opening hours, marking closing after midnight', async () => {
    serveKyiv();
    renderApp('/restaurants/1/day?date=2026-12-10');

    expect(await screen.findByRole('heading', { name: 'Smak Kyiv' })).toBeInTheDocument();
    expect(screen.getByText('Sobornyi St, 44, Kyiv')).toBeInTheDocument();
    expect(screen.getByTestId('opening-hours')).toHaveTextContent('Open 18:00–02:00 (closes after midnight)');
  });

  it('shows plain opening hours for a restaurant that closes before midnight', async () => {
    serveKyiv();
    renderApp('/restaurants/2/day?date=2026-12-10');

    expect(await screen.findByTestId('opening-hours')).toHaveTextContent('Open 10:00–22:00');
    expect(screen.getByTestId('opening-hours')).not.toHaveTextContent('midnight');
  });

  it('lists the day in start-time order with every field and a distinct badge per status', async () => {
    serveKyiv((date) => (date === '2026-12-10' ? dayRows : []));
    renderApp('/restaurants/1/day?date=2026-12-10');

    const table = await screen.findByRole('table', { name: 'Reservations' });
    const rows = within(table).getAllByRole('row').slice(1);
    expect(rows).toHaveLength(5);
    expect(screen.getByText('5 reservations')).toBeInTheDocument();

    const cells = (i: number) => within(rows[i]!).getAllByRole('cell').map((c) => c.textContent);
    expect(cells(0)).toEqual(['18:00–19:30', '#3', 'Olena Kovalenko', '2', '1h 30m', 'Created']);
    expect(cells(1)).toEqual(['19:00–21:00', '#1', 'Taras Shevchuk', '4', '2h', 'Confirmed']);
    expect(cells(2)).toEqual(['20:00–21:00', '#5', 'Iryna Bondar', '1', '1h', 'Completed']);
    expect(cells(3)).toEqual(['21:15–23:15', '#2', 'Andrii Melnyk', '3', '2h', 'Cancelled']);
    expect(cells(4)).toEqual(['23:30–01:30', '#4', 'Mariia Tkachenko', '6', '2h', 'No-show']);

    const badges = rows.map((r) => within(r).getByText(/Created|Confirmed|Completed|Cancelled|No-show/).closest<HTMLElement>('[data-status]')!);
    const looks = badges.map((b) => `${b.getAttribute('data-variant')}|${b.getAttribute('style')}`);
    expect(badges.map((b) => b.getAttribute('data-status'))).toEqual(['Created', 'Confirmed', 'Completed', 'Cancelled', 'NoShow']);
    expect(new Set(looks).size).toBe(5);
  });

  it('moves between days with prev/next, keeping the day in the URL and supporting back', async () => {
    const requests = serveKyiv((date) => (date === '2026-12-11' ? [dayRows[1]] : []));
    const user = userEvent.setup();
    renderApp('/restaurants/1/day?date=2026-12-10');
    await screen.findByText('No reservations on this day.');

    await user.click(screen.getByRole('button', { name: 'Next day' }));
    expect(location()).toBe('/restaurants/1/day?date=2026-12-11');
    expect(await screen.findByRole('heading', { name: /Friday 11 December 2026/ })).toBeInTheDocument();
    expect(await screen.findByText('Taras Shevchuk')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Previous day' }));
    await user.click(screen.getByRole('button', { name: 'Previous day' }));
    expect(location()).toBe('/restaurants/1/day?date=2026-12-09');
    expect(await screen.findByRole('heading', { name: /Wednesday 9 December 2026/ })).toBeInTheDocument();

    await user.click(screen.getByTestId('history-back'));
    expect(location()).toBe('/restaurants/1/day?date=2026-12-10');
    expect(await screen.findByRole('heading', { name: /Thursday 10 December 2026/ })).toBeInTheDocument();

    const requested = requests.map((q) => q.get('Date'));
    expect(requested.slice(0, 2)).toEqual(['2026-12-10', '2026-12-11']);
    expect(requested).toContain('2026-12-09');
    expect(requested.at(-1)).toBe('2026-12-10');
  });

  it('jumps to a day picked from the calendar', async () => {
    const requests = serveKyiv((date) => (date === '2026-12-24' ? [dayRows[0]] : []));
    const user = userEvent.setup();
    renderApp('/restaurants/1/day?date=2026-12-10');
    await screen.findByText('No reservations on this day.');

    await user.click(screen.getByRole('button', { name: 'Day' }));
    await user.click(await screen.findByRole('button', { name: '24 December 2026' }, { timeout: 3000 }));

    expect(location()).toBe('/restaurants/1/day?date=2026-12-24');
    expect(await screen.findByText('Olena Kovalenko')).toBeInTheDocument();
    expect(requests.at(-1)!.get('Date')).toBe('2026-12-24');
  });

  it('"Today" returns to the Kyiv day', async () => {
    serveKyiv();
    const user = userEvent.setup();
    renderApp('/restaurants/1/day?date=2026-11-01');
    await screen.findByText('No reservations on this day.');

    await user.click(screen.getByRole('button', { name: 'Today' }));
    expect(location()).toBe('/restaurants/1/day?date=2026-12-10');
  });

  it('restores the restaurant and day from a shared link', async () => {
    const requests = serveKyiv((date) => (date === '2027-01-05' ? [dayRows[2]] : []));
    renderApp('/restaurants/2/day?date=2027-01-05');

    expect(await screen.findByRole('heading', { name: 'Smak Lviv' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: /Tuesday 5 January 2027/ })).toBeInTheDocument();
    expect(await screen.findByText('Iryna Bondar')).toBeInTheDocument();
    expect(requests[0]!.get('RestaurantId')).toBe('2');
    expect(requests[0]!.get('Date')).toBe('2027-01-05');
  });

  it('falls back to today and cleans the URL when the date is malformed', async () => {
    const requests = serveKyiv();
    renderApp('/restaurants/1/day?date=2026-02-30');

    await screen.findByText('No reservations on this day.');
    expect(location()).toBe('/restaurants/1/day');
    expect(requests.every((q) => q.get('Date') === '2026-12-10')).toBe(true);
  });

  it('shows an empty state when the day has no reservations', async () => {
    serveKyiv();
    renderApp('/restaurants/1/day?date=2026-12-10');

    expect(await screen.findByText('No reservations on this day.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('shows an error with a retry that refetches the list', async () => {
    let calls = 0;
    server.use(
      http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
      http.get(apiUrl('/reservations'), () => {
        calls += 1;
        return calls === 1
          ? HttpResponse.json({ title: 'Server error', status: 500, traceId: 'trace-7' }, { status: 500 })
          : HttpResponse.json(paged([dayRows[0]]));
      }),
    );
    const user = userEvent.setup();
    renderApp('/restaurants/1/day?date=2026-12-10');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Could not load reservations');
    expect(alert).toHaveTextContent('trace-7');

    await user.click(within(alert).getByRole('button', { name: 'Retry' }));

    expect(await screen.findByText('Olena Kovalenko')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(calls).toBe(2);
  });

  it('shows "not found" with a link back for an unknown restaurant', async () => {
    server.use(
      http.get(apiUrl('/restaurants/99'), () =>
        HttpResponse.json({ title: 'Not found', status: 404, detail: "Restaurant with id '99' was not found." }, { status: 404 }),
      ),
      http.get(apiUrl('/reservations'), () =>
        HttpResponse.json({ title: 'Not found', status: 404, detail: "Restaurant with id '99' was not found." }, { status: 404 }),
      ),
    );
    renderApp('/restaurants/99/day');

    expect(await screen.findByRole('heading', { name: 'Restaurant not found' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to restaurants' })).toHaveAttribute('href', '/');
  });
});

describe('Day view status filter and paging', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-09T22:30:00Z'));
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  const statuses = ['Created', 'Confirmed', 'Confirmed', 'Cancelled', 'Completed'] as const;
  /** 45 reservations every 5 minutes from 18:00; every 5th row from index 1 and 2 is Confirmed (18 in all). */
  const busyDay = Array.from({ length: 45 }, (_, i) => {
    const minutes = 18 * 60 + i * 5;
    const hhmm = `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}`;
    return row({ id: 100 + i, customerName: `Guest ${i + 1}`, tableNumber: (i % 9) + 1, startsAt: `2026-12-10T${hhmm}:00`, status: statuses[i % 5] });
  });

  /** A server that filters by Status and pages like the real list endpoint. */
  function serveBusyDay() {
    const requests: URLSearchParams[] = [];
    server.use(
      http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
      http.get(apiUrl('/reservations'), ({ request }) => {
        const query = new URL(request.url).searchParams;
        requests.push(query);
        const status = query.get('Status');
        const page = Number(query.get('Page') ?? 1);
        const pageSize = Number(query.get('PageSize') ?? 20);
        const matching = query.get('Date') === '2026-12-10' ? busyDay.filter((r) => !status || r.status === status) : [];
        return HttpResponse.json({
          items: matching.slice((page - 1) * pageSize, page * pageSize),
          page,
          pageSize,
          totalCount: matching.length,
        });
      }),
    );
    return requests;
  }

  const customers = async () => {
    const table = await screen.findByRole('table', { name: 'Reservations' });
    return within(table).getAllByRole('row').slice(1).map((r) => within(r).getAllByRole('cell')[2]!.textContent);
  };

  it('loads the first page of 20, filters by status, then pages, keeping it all in the URL', async () => {
    const requests = serveBusyDay();
    const user = userEvent.setup();
    renderApp('/restaurants/1/day?date=2026-12-10');

    // Load: page 1 of 3 with the default size, all statuses.
    expect(await customers()).toHaveLength(20);
    expect(screen.getByTestId('reservation-count')).toHaveTextContent('45 reservations · showing 1–20');
    expect(requests[0]!.get('Status')).toBeNull();
    expect(requests[0]!.get('Page')).toBe('1');
    expect(requests[0]!.get('PageSize')).toBe('20');
    expect(screen.getByRole('button', { name: 'Page 3' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Page 4' })).not.toBeInTheDocument();

    // Go to page 2 first, so that filtering visibly resets the page.
    await user.click(screen.getByRole('button', { name: 'Page 2' }));
    expect(location()).toBe('/restaurants/1/day?date=2026-12-10&page=2');
    await waitFor(async () => expect((await customers())[0]).toBe('Guest 21'));

    // Filter: only Confirmed is requested, the URL keeps it, and the page goes back to 1.
    await user.click(screen.getByRole('radio', { name: 'Confirmed' }));
    expect(location()).toBe('/restaurants/1/day?date=2026-12-10&status=Confirmed');
    await waitFor(() => expect(screen.getByTestId('reservation-count')).toHaveTextContent(/^18 Confirmed reservations$/));
    expect(requests.at(-1)!.get('Status')).toBe('Confirmed');
    expect(requests.at(-1)!.get('Page')).toBe('1');
    const confirmed = await customers();
    expect(confirmed).toHaveLength(18);
    expect(confirmed.slice(0, 4)).toEqual(['Guest 2', 'Guest 3', 'Guest 7', 'Guest 8']);
    expect(screen.queryByRole('button', { name: 'Page 2' })).not.toBeInTheDocument();

    // Page size: 10 rows per page splits the 18 into two pages.
    await user.selectOptions(screen.getByRole('combobox', { name: 'Rows per page' }), '10');
    expect(location()).toBe('/restaurants/1/day?date=2026-12-10&status=Confirmed&pageSize=10');
    await waitFor(() => expect(screen.getByTestId('reservation-count')).toHaveTextContent('18 Confirmed reservations · showing 1–10'));

    // Page: the next page shows the remaining 8, and is requested with the filter.
    await user.click(screen.getByRole('button', { name: 'Next page' }));
    expect(location()).toBe('/restaurants/1/day?date=2026-12-10&status=Confirmed&pageSize=10&page=2');
    await waitFor(() => expect(screen.getByTestId('reservation-count')).toHaveTextContent('showing 11–18'));
    expect(await customers()).toHaveLength(8);
    expect(screen.getByRole('button', { name: 'Page 2' })).toHaveAttribute('aria-current', 'page');
    expect(requests.at(-1)!.get('Status')).toBe('Confirmed');
    expect(requests.at(-1)!.get('Page')).toBe('2');
    expect(requests.at(-1)!.get('PageSize')).toBe('10');

    // Back to all statuses resets the page and keeps the size.
    await user.click(screen.getByRole('radio', { name: 'All' }));
    expect(location()).toBe('/restaurants/1/day?date=2026-12-10&pageSize=10');
    await waitFor(() => expect(screen.getByTestId('reservation-count')).toHaveTextContent('45 reservations · showing 1–10'));
  });

  it('changing the day resets the page to 1 and keeps the filter', async () => {
    const requests = serveBusyDay();
    const user = userEvent.setup();
    renderApp('/restaurants/1/day?date=2026-12-10&status=Created&page=2&pageSize=5');

    await waitFor(() => expect(screen.getByTestId('reservation-count')).toHaveTextContent('9 Created reservations · showing 6–9'));
    expect(requests[0]!.get('Page')).toBe('2');
    expect(requests[0]!.get('PageSize')).toBe('5');

    await user.click(screen.getByRole('button', { name: 'Next day' }));
    expect(location()).toBe('/restaurants/1/day?date=2026-12-11&status=Created&pageSize=5');
    expect(await screen.findByText('No Created reservations on this day.')).toBeInTheDocument();
    expect(requests.at(-1)!.get('Page')).toBe('1');
    expect(requests.at(-1)!.get('Status')).toBe('Created');
  });

  it('restores filter and page from a shared link, and drops malformed values from the URL', async () => {
    const requests = serveBusyDay();
    renderApp('/restaurants/1/day?date=2026-12-10&status=Bogus&page=0&pageSize=500');

    expect(await customers()).toHaveLength(20);
    expect(location()).toBe('/restaurants/1/day?date=2026-12-10');
    expect(requests.every((q) => q.get('Status') === null && q.get('Page') === '1' && q.get('PageSize') === '20')).toBe(true);
    expect(screen.getByRole('radio', { name: 'All' })).toBeChecked();
  });

  it('allows page sizes up to 100', async () => {
    serveBusyDay();
    const user = userEvent.setup();
    renderApp('/restaurants/1/day?date=2026-12-10');
    await customers();

    const sizes = within(screen.getByRole('combobox', { name: 'Rows per page' })).getAllByRole('option').map((o) => o.textContent);
    expect(sizes).toEqual(['10', '20', '50', '100']);
    await user.selectOptions(screen.getByRole('combobox', { name: 'Rows per page' }), '100');
    expect(location()).toBe('/restaurants/1/day?date=2026-12-10&pageSize=100');
    await waitFor(async () => expect(await customers()).toHaveLength(45));
    expect(screen.getByTestId('reservation-count')).toHaveTextContent(/^45 reservations$/);
  });

  it('explains an empty page beyond the end and lets the admin go back', async () => {
    serveBusyDay();
    const user = userEvent.setup();
    renderApp('/restaurants/1/day?date=2026-12-10&page=9');

    expect(await screen.findByText('Page 9 is empty. There are 3 pages.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Page 1' }));
    expect(location()).toBe('/restaurants/1/day?date=2026-12-10');
    expect(await customers()).toHaveLength(20);
  });
});
