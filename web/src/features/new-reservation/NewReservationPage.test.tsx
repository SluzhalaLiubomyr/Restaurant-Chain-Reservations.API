import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { apiUrl, server } from '../../test/server';
import { renderApp } from '../../test/render';

const lviv = { id: 2, name: 'Smak Lviv', address: 'Hrushevskoho St, 8, Lviv', openTime: '10:00:00', closeTime: '22:00:00', closesAfterMidnight: false };
const kyiv = { id: 1, name: 'Smak Kyiv', address: 'Sobornyi St, 44, Kyiv', openTime: '18:00:00', closeTime: '02:00:00', closesAfterMidnight: true };

const table = (id: number, number: number, seats: number) => ({ id, restaurantId: 1, number, seats });

/** Serves both restaurants and records every availability query, answering with `tablesFor(query)`. */
function serve(tablesFor: (query: URLSearchParams) => unknown[] = () => []) {
  const requests: URLSearchParams[] = [];
  server.use(
    http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
    http.get(apiUrl('/restaurants/2'), () => HttpResponse.json(lviv)),
    http.get(apiUrl('/reservations'), () => HttpResponse.json({ items: [], page: 1, pageSize: 20, totalCount: 0 })),
    http.get(apiUrl('/restaurants/:id/available-tables'), ({ request }) => {
      const query = new URL(request.url).searchParams;
      requests.push(query);
      return HttpResponse.json(tablesFor(query));
    }),
  );
  return requests;
}

const location = () => screen.getByTestId('location').textContent;
const timeSelect = () => screen.getByRole('combobox', { name: /Start time/ }) as HTMLSelectElement;
const timeOptions = () =>
  within(timeSelect())
    .getAllByRole('option')
    .filter((o) => !(o as HTMLOptionElement).disabled)
    .map((o) => o.textContent);
const findButton = () => screen.getByRole('button', { name: 'Find free tables' });

async function openForm(route: string) {
  const user = userEvent.setup();
  renderApp(route);
  await screen.findByRole('heading', { name: '1. Find a free table' });
  return user;
}

async function pickTime(user: ReturnType<typeof userEvent.setup>, label: string) {
  await user.selectOptions(timeSelect(), screen.getByRole('option', { name: label }));
}

describe('New reservation: available-table search', () => {
  beforeEach(() => {
    // 2026-12-10 12:00 UTC = 14:00 in Kyiv (UTC+2). The test's browser zone is America/Los_Angeles.
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-10T12:00:00Z'));
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('opens from the day view pre-filled with the restaurant and day', async () => {
    serve();
    const user = userEvent.setup();
    renderApp('/restaurants/2/day?date=2026-12-12');

    await user.click(await screen.findByRole('link', { name: 'New reservation' }));

    expect(location()).toBe('/restaurants/2/reservations/new?date=2026-12-12');
    expect(await screen.findByText('Smak Lviv')).toBeInTheDocument();
    expect(screen.getByTestId('opening-hours')).toHaveTextContent('Open 10:00–22:00');
    expect(screen.getByRole('button', { name: 'Date' })).toHaveTextContent('Sat 12 Dec 2026');
    expect(screen.getByRole('link', { name: '← Back to the day view' })).toHaveAttribute(
      'href',
      '/restaurants/2/day?date=2026-12-12',
    );
  });

  it('defaults the duration to 2 hours and offers 15-minute starts inside opening hours', async () => {
    serve();
    await openForm('/restaurants/2/reservations/new?date=2026-12-12');

    expect(screen.getByRole('radio', { name: '2h' })).toBeChecked();
    const options = timeOptions();
    expect(options.slice(0, 3)).toEqual(['10:00', '10:15', '10:30']);
    // A 2-hour visit must end by the 22:00 closing.
    expect(options.at(-1)).toBe('20:00');
    expect(options).toHaveLength(41);
  });

  it('offers no start time in the past today', async () => {
    serve();
    await openForm('/restaurants/2/reservations/new?date=2026-12-10');

    expect(timeOptions()[0]).toBe('14:00');
  });

  it('continues past midnight for an overnight restaurant and searches the real calendar date', async () => {
    const requests = serve(() => [table(1, 1, 4)]);
    const user = await openForm('/restaurants/1/reservations/new?date=2026-12-12');

    const options = timeOptions();
    expect(options[0]).toBe('18:00');
    expect(options.at(-1)).toBe('00:00 (after midnight)');

    await user.click(screen.getByRole('radio', { name: '1h' }));
    expect(timeOptions().at(-1)).toBe('01:00 (after midnight)');

    await pickTime(user, '01:00 (after midnight)');
    await user.click(findButton());

    await screen.findByRole('table', { name: 'Free tables' });
    expect(requests).toHaveLength(1);
    // The 01:00 slot after the evening of the 12th is the 13th, 01:00 on the calendar.
    expect(requests[0]!.get('Date')).toBe('2026-12-13');
    expect(requests[0]!.get('Time')).toBe('01:00');
    expect(requests[0]!.get('Duration')).toBe('60');
    expect(screen.getByTestId('search-summary')).toHaveTextContent('Saturday 12 December 2026, 01:00 (after midnight), 1h');
  });

  it('lists the free tables by number with their seats', async () => {
    const requests = serve(() => [table(13, 7, 6), table(11, 2, 2), table(12, 4, 4)]);
    const user = await openForm('/restaurants/2/reservations/new?date=2026-12-12');

    await pickTime(user, '19:30');
    await user.clear(screen.getByRole('textbox', { name: 'Guests' }));
    await user.type(screen.getByRole('textbox', { name: 'Guests' }), '2');
    await user.click(findButton());

    const results = await screen.findByRole('table', { name: 'Free tables' });
    const rows = within(results).getAllByRole('row').slice(1).map((r) => r.textContent);
    expect(rows).toEqual(['Table 22Choose', 'Table 44Choose', 'Table 76Choose']);
    expect(screen.getByTestId('search-summary')).toHaveTextContent(
      '3 tables are free for Saturday 12 December 2026, 19:30, 2h, 2 guests.',
    );
    expect(requests[0]!.get('Date')).toBe('2026-12-12');
    expect(requests[0]!.get('Time')).toBe('19:30');
    expect(requests[0]!.get('Duration')).toBe('120');
    expect(requests[0]!.get('Guests')).toBe('2');
  });

  it('explains why when no table is free', async () => {
    serve(() => []);
    const user = await openForm('/restaurants/2/reservations/new?date=2026-12-12');

    await pickTime(user, '19:30');
    await user.click(findButton());

    const empty = await screen.findByRole('status');
    expect(empty).toHaveTextContent('No free tables');
    expect(empty).toHaveTextContent('fully booked');
    expect(empty).toHaveTextContent('opening hours');
    expect(empty).toHaveTextContent('booking window');
  });

  it('accepts a custom duration from 30 to 360 minutes', async () => {
    const requests = serve(() => [table(1, 1, 4)]);
    const user = await openForm('/restaurants/2/reservations/new?date=2026-12-12');

    await user.click(screen.getByRole('radio', { name: 'Custom' }));
    const custom = screen.getByRole('textbox', { name: 'Custom duration in minutes' });
    await user.clear(custom);
    await user.type(custom, '400');
    expect(screen.getByText('Enter 30–360 minutes.')).toBeInTheDocument();
    await pickTime(user, '12:00');
    expect(findButton()).toBeDisabled();

    await user.clear(custom);
    await user.type(custom, '45');
    expect(screen.queryByText('Enter 30–360 minutes.')).not.toBeInTheDocument();
    expect(timeOptions().at(-1)).toBe('21:15');
    await user.click(findButton());

    await screen.findByRole('table', { name: 'Free tables' });
    expect(requests[0]!.get('Duration')).toBe('45');
  });

  it('clears the results when any input changes', async () => {
    const requests = serve(() => [table(1, 1, 4)]);
    const user = await openForm('/restaurants/2/reservations/new?date=2026-12-12');
    const results = () => screen.queryByRole('table', { name: 'Free tables' });
    const search = async () => {
      await user.click(findButton());
      await screen.findByRole('table', { name: 'Free tables' });
    };

    await pickTime(user, '19:30');
    await search();

    // Start time
    await pickTime(user, '19:45');
    expect(results()).not.toBeInTheDocument();
    await search();

    // Guests
    await user.type(screen.getByRole('textbox', { name: 'Guests' }), '0');
    expect(results()).not.toBeInTheDocument();
    await user.clear(screen.getByRole('textbox', { name: 'Guests' }));
    await user.type(screen.getByRole('textbox', { name: 'Guests' }), '4');
    await search();

    // Duration
    await user.click(screen.getByRole('radio', { name: '1h 30m' }));
    expect(results()).not.toBeInTheDocument();
    await search();

    // Date (the chosen time carries over when it is still valid)
    await user.click(screen.getByRole('button', { name: 'Date' }));
    await user.click(await screen.findByRole('button', { name: '13 December 2026' }, { timeout: 3000 }));
    expect(results()).not.toBeInTheDocument();
    expect(timeSelect()).toHaveDisplayValue('19:45');
    await search();

    expect(requests.map((q) => [q.get('Date'), q.get('Time'), q.get('Duration'), q.get('Guests')])).toEqual([
      ['2026-12-12', '19:30', '120', '2'],
      ['2026-12-12', '19:45', '120', '2'],
      ['2026-12-12', '19:45', '120', '4'],
      ['2026-12-12', '19:45', '90', '4'],
      ['2026-12-13', '19:45', '90', '4'],
    ]);
  });

  it('searches again with the same inputs, never reusing an older answer', async () => {
    let free = [table(1, 1, 4), table(2, 2, 4)];
    const requests = serve(() => free);
    const user = await openForm('/restaurants/2/reservations/new?date=2026-12-12');

    await pickTime(user, '19:30');
    await user.click(findButton());
    expect(await screen.findByText('Table 2')).toBeInTheDocument();

    free = [table(1, 1, 4)];
    await user.click(findButton());
    await waitFor(() => expect(screen.queryByText('Table 2')).not.toBeInTheDocument());
    expect(requests).toHaveLength(2);
  });

  it('disables days before today and more than 30 days ahead', async () => {
    serve();
    const user = await openForm('/restaurants/2/reservations/new?date=2026-12-10');

    await user.click(screen.getByRole('button', { name: 'Date' }));
    expect(await screen.findByRole('button', { name: '9 December 2026' }, { timeout: 3000 })).toBeDisabled();
    expect(screen.getByRole('button', { name: '10 December 2026' })).toBeEnabled();
    expect(screen.getByRole('button', { name: '31 December 2026' })).toBeEnabled();

    // 9 January 2027 (today + 30) is the last bookable day.
    await user.click(screen.getByRole('button', { name: /next month/i }));
    expect(await screen.findByRole('button', { name: '9 January 2027' })).toBeEnabled();
    expect(screen.getByRole('button', { name: '10 January 2027' })).toBeDisabled();
  });

  it('starts on today when the day from the link is outside the bookable range', async () => {
    serve();
    await openForm('/restaurants/2/reservations/new?date=2026-11-01');

    expect(screen.getByRole('button', { name: 'Date' })).toHaveTextContent('Thu 10 Dec 2026');
  });

  it('shows 400 field errors next to their inputs', async () => {
    server.use(
      http.get(apiUrl('/restaurants/2'), () => HttpResponse.json(lviv)),
      http.get(apiUrl('/restaurants/:id/available-tables'), () =>
        HttpResponse.json(
          { title: 'One or more validation errors occurred.', status: 400, errors: { Guests: ['The field Guests must be between 1 and 2147483647.'] } },
          { status: 400 },
        ),
      ),
    );
    const user = await openForm('/restaurants/2/reservations/new?date=2026-12-12');

    await pickTime(user, '19:30');
    await user.click(findButton());

    expect(await screen.findByText('The field Guests must be between 1 and 2147483647.')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('shows a load error with retry', async () => {
    let fail = true;
    server.use(
      http.get(apiUrl('/restaurants/2'), () => HttpResponse.json(lviv)),
      http.get(apiUrl('/restaurants/:id/available-tables'), () =>
        fail ? HttpResponse.json({ title: 'Server error', status: 500, traceId: 'abc-123' }, { status: 500 }) : HttpResponse.json([table(1, 3, 4)]),
      ),
    );
    const user = await openForm('/restaurants/2/reservations/new?date=2026-12-12');

    await pickTime(user, '19:30');
    await user.click(findButton());

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Could not search for free tables');
    expect(alert).toHaveTextContent('Trace id: abc-123');

    fail = false;
    await user.click(within(alert).getByRole('button', { name: 'Retry' }));
    expect(await screen.findByText('Table 3')).toBeInTheDocument();
  });

  it('shows "not found" for an unknown restaurant', async () => {
    server.use(
      http.get(apiUrl('/restaurants/99'), () =>
        HttpResponse.json({ title: 'Not Found', status: 404, detail: 'Restaurant 99 was not found.' }, { status: 404 }),
      ),
    );
    renderApp('/restaurants/99/reservations/new');

    expect(await screen.findByRole('heading', { name: 'Restaurant not found' })).toBeInTheDocument();
  });
});
