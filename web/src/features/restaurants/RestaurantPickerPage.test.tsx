import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { apiUrl, server } from '../../test/server';
import { renderApp } from '../../test/render';

const restaurants = [
  { id: 1, name: 'Smak Kyiv', address: 'Sobornyi St, 44, Kyiv', openTime: '09:00:00', closeTime: '00:00:00', closesAfterMidnight: true },
  { id: 2, name: 'Smak Lviv', address: 'Hrushevskoho St, 8, Lviv', openTime: '10:00:00', closeTime: '22:00:00', closesAfterMidnight: false },
];

describe('Restaurant picker', () => {
  it('loads restaurants, shows name and address, and opens the day view', async () => {
    server.use(
      http.get(apiUrl('/restaurants'), () => HttpResponse.json(restaurants)),
      http.get(apiUrl('/restaurants/2'), () => HttpResponse.json(restaurants[1])),
      http.get(apiUrl('/reservations'), () => HttpResponse.json({ items: [], page: 1, pageSize: 20, totalCount: 0 })),
    );
    const user = userEvent.setup();
    renderApp('/');

    expect(screen.getByLabelText('Loading restaurants')).toBeInTheDocument();

    const list = await screen.findByRole('list');
    const items = within(list).getAllByRole('listitem');
    expect(items).toHaveLength(2);
    expect(items[0]).toHaveTextContent('Smak Kyiv');
    expect(items[0]).toHaveTextContent('Sobornyi St, 44, Kyiv');
    expect(items[1]).toHaveTextContent('Smak Lviv');
    expect(items[1]).toHaveTextContent('Hrushevskoho St, 8, Lviv');

    await user.click(screen.getByRole('link', { name: /Smak Lviv/ }));

    expect(await screen.findByRole('heading', { name: 'Smak Lviv' })).toBeInTheDocument();
    expect(screen.getByTestId('location')).toHaveTextContent('/restaurants/2/day');
    expect(await screen.findByText('No reservations on this day.')).toBeInTheDocument();
  });

  it('shows an error with a retry that reloads the list', async () => {
    let calls = 0;
    server.use(
      http.get(apiUrl('/restaurants'), () => {
        calls += 1;
        return calls === 1
          ? HttpResponse.json(
              { title: 'Server error', status: 500, detail: 'An unexpected error occurred.', traceId: 'trace-42' },
              { status: 500 },
            )
          : HttpResponse.json(restaurants);
      }),
    );
    const user = userEvent.setup();
    renderApp('/');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Could not load restaurants');
    expect(alert).toHaveTextContent('trace-42');

    await user.click(within(alert).getByRole('button', { name: 'Retry' }));

    expect(await screen.findByText('Smak Kyiv')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(calls).toBe(2);
  });

  it('shows an empty state when there are no restaurants', async () => {
    server.use(http.get(apiUrl('/restaurants'), () => HttpResponse.json([])));
    renderApp('/');

    expect(await screen.findByText('There are no restaurants yet.')).toBeInTheDocument();
  });
});
