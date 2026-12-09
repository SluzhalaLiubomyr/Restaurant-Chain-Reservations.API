import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { apiUrl, server } from '../../test/server';
import { renderApp } from '../../test/render';
import { queryKeys } from '../../api/queryKeys';

const kyiv = { id: 1, name: 'Smak Kyiv', address: 'Sobornyi St, 44, Kyiv', openTime: '18:00:00', closeTime: '02:00:00', closesAfterMidnight: true };

// Far from "now", so the time gating is stable whenever the tests run.
const FUTURE = { startsAt: '2099-12-10T19:00:00', endsAt: '2099-12-10T21:00:00' };
const PAST = { startsAt: '2020-12-10T19:00:00', endsAt: '2020-12-10T21:00:00' };

type Status = 'Created' | 'Confirmed' | 'Completed' | 'Cancelled' | 'NoShow';
const reservation = (over: Partial<{ status: Status; startsAt: string; endsAt: string; orderId: number | null }> = {}) => ({
  id: 12, customerId: 7, customerName: 'Taras Shevchuk', tableId: 3, tableNumber: 5, restaurantId: 1,
  ...FUTURE, durationMinutes: 120, guestCount: 4, status: 'Created' as Status, orderId: null as number | null,
  ...over,
});

/**
 * A tiny in-memory API for reservation 12: GET returns the current state, and the action
 * endpoints apply the transition (or the `fail` answer). Counts every call.
 */
function serve(initial: ReturnType<typeof reservation>, fail?: { status: number; body: object; after?: Status }) {
  let current = initial;
  const calls = { get: 0, confirm: 0, cancel: 0, noShow: 0 };
  const transition = (key: 'confirm' | 'cancel' | 'noShow', to: Status) => () => {
    calls[key] += 1;
    if (fail) {
      if (fail.after) current = { ...current, status: fail.after };
      return HttpResponse.json(fail.body, { status: fail.status });
    }
    current = { ...current, status: to };
    return HttpResponse.json(current);
  };
  server.use(
    http.get(apiUrl('/restaurants/1'), () => HttpResponse.json(kyiv)),
    http.get(apiUrl('/reservations/12'), () => {
      calls.get += 1;
      return HttpResponse.json(current);
    }),
    http.post(apiUrl('/reservations/12/confirm'), transition('confirm', 'Confirmed')),
    http.post(apiUrl('/reservations/12/cancel'), transition('cancel', 'Cancelled')),
    http.post(apiUrl('/reservations/12/no-show'), transition('noShow', 'NoShow')),
  );
  return calls;
}

const toolbar = () => screen.queryByRole('toolbar', { name: 'Reservation actions' });
const actionNames = () =>
  within(toolbar()!)
    .getAllByRole('button')
    .map((b) => b.textContent);
const status = () => screen.getByText(/^(Created|Confirmed|Completed|Cancelled|No-show)$/, { selector: '[data-status] *, [data-status]' });

async function openCard() {
  const app = renderApp('/reservations/12');
  await screen.findByRole('heading', { name: 'Reservation #12' });
  return app;
}

/** Puts a day list in the cache, so tests can see it invalidated. */
function seedDayList(queryClient: ReturnType<typeof renderApp>['queryClient']) {
  const key = queryKeys.dayReservations({ restaurantId: 1, date: '2099-12-10', page: 1, pageSize: 20 });
  queryClient.setQueryData(key, { items: [], page: 1, pageSize: 20, totalCount: 0 });
  return () => queryClient.getQueryState(key)?.isInvalidated;
}

describe('Reservation status actions', () => {
  it('offers Confirm and Cancel for a Created reservation before its start', async () => {
    serve(reservation());
    await openCard();

    expect(actionNames()).toEqual(['Confirm', 'Cancel reservation']);
  });

  it('confirms without asking, shows the new status and invalidates the day list', async () => {
    const calls = serve(reservation());
    const user = userEvent.setup();
    const { queryClient } = await openCard();
    const listInvalidated = seedDayList(queryClient);

    await user.click(within(toolbar()!).getByRole('button', { name: 'Confirm' }));

    expect(await screen.findByText('Reservation confirmed.')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(calls.confirm).toBe(1);
    await waitFor(() => expect(status()).toHaveTextContent('Confirmed'));
    expect(actionNames()).toEqual(['Cancel reservation']);
    expect(listInvalidated()).toBe(true);
  });

  it('asks before cancelling, and "Keep reservation" sends nothing', async () => {
    const calls = serve(reservation({ status: 'Confirmed' }));
    const user = userEvent.setup();
    await openCard();

    await user.click(within(toolbar()!).getByRole('button', { name: 'Cancel reservation' }));
    const dialog = await screen.findByRole('dialog', { name: 'Cancel this reservation?' });
    expect(dialog).toHaveTextContent("Taras Shevchuk's booking of table #5 on Thursday 10 December 2099 at 19:00");
    await user.click(within(dialog).getByRole('button', { name: 'Keep reservation' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(calls.cancel).toBe(0);
    expect(status()).toHaveTextContent('Confirmed');
  });

  it('cancels after confirmation and shows the reservation as read-only', async () => {
    const calls = serve(reservation({ status: 'Confirmed' }));
    const user = userEvent.setup();
    const { queryClient } = await openCard();
    const listInvalidated = seedDayList(queryClient);

    await user.click(within(toolbar()!).getByRole('button', { name: 'Cancel reservation' }));
    const dialog = await screen.findByRole('dialog', { name: 'Cancel this reservation?' });
    await user.click(within(dialog).getByRole('button', { name: 'Cancel reservation' }));

    expect(await screen.findByText('Reservation cancelled. The table is free again.')).toBeInTheDocument();
    expect(calls.cancel).toBe(1);
    expect(await screen.findByTestId('final-status')).toHaveTextContent('Cancelled · read-only');
    expect(toolbar()).not.toBeInTheDocument();
    expect(listInvalidated()).toBe(true);
  });

  it('offers only No-show once the reservation has started, and marks it after confirmation', async () => {
    const calls = serve(reservation({ status: 'Confirmed', ...PAST }));
    const user = userEvent.setup();
    await openCard();

    expect(actionNames()).toEqual(['Mark as no-show']);
    await user.click(within(toolbar()!).getByRole('button', { name: 'Mark as no-show' }));
    const dialog = await screen.findByRole('dialog', { name: 'Mark as no-show?' });
    expect(dialog).toHaveTextContent('Taras Shevchuk did not arrive for table #5 at 19:00');
    await user.click(within(dialog).getByRole('button', { name: 'Mark as no-show' }));

    expect(await screen.findByText('Reservation marked as no-show. The table is free again.')).toBeInTheDocument();
    expect(calls.noShow).toBe(1);
    expect(await screen.findByTestId('final-status')).toHaveTextContent('No-show · read-only');
    expect(toolbar()).not.toBeInTheDocument();
  });

  it.each<Status>(['Completed', 'Cancelled', 'NoShow'])('shows no actions for a %s reservation', async (s) => {
    serve(reservation({ status: s, orderId: s === 'Completed' ? 31 : null }));
    await openCard();

    expect(toolbar()).not.toBeInTheDocument();
  });

  it('shows no actions for a Confirmed reservation that has an order', async () => {
    serve(reservation({ status: 'Confirmed', orderId: 31 }));
    await openCard();

    expect(toolbar()).not.toBeInTheDocument();
  });

  it('cannot be submitted twice while a request is in flight', async () => {
    let release!: () => void;
    const gate = new Promise<void>((resolve) => (release = resolve));
    let posts = 0;
    serve(reservation());
    server.use(
      http.post(apiUrl('/reservations/12/confirm'), async () => {
        posts += 1;
        await gate;
        return HttpResponse.json(reservation({ status: 'Confirmed' }));
      }),
    );
    const user = userEvent.setup();
    await openCard();

    const confirm = within(toolbar()!).getByRole('button', { name: 'Confirm' });
    await user.click(confirm);
    await waitFor(() => expect(confirm).toHaveAttribute('data-loading', 'true'));
    expect(confirm).toBeDisabled();
    expect(within(toolbar()!).getByRole('button', { name: 'Cancel reservation' })).toBeDisabled();
    await user.click(confirm);
    await user.click(within(toolbar()!).getByRole('button', { name: 'Cancel reservation' }));

    release();
    expect(await screen.findByText('Reservation confirmed.')).toBeInTheDocument();
    expect(posts).toBe(1);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('keeps the dialog open and blocks a second click while cancelling', async () => {
    let release!: () => void;
    const gate = new Promise<void>((resolve) => (release = resolve));
    let posts = 0;
    serve(reservation({ status: 'Confirmed' }));
    server.use(
      http.post(apiUrl('/reservations/12/cancel'), async () => {
        posts += 1;
        await gate;
        return HttpResponse.json(reservation({ status: 'Cancelled' }));
      }),
    );
    const user = userEvent.setup();
    await openCard();

    await user.click(within(toolbar()!).getByRole('button', { name: 'Cancel reservation' }));
    const dialog = await screen.findByRole('dialog', { name: 'Cancel this reservation?' });
    const submit = within(dialog).getByRole('button', { name: 'Cancel reservation' });
    await user.click(submit);
    await waitFor(() => expect(submit).toHaveAttribute('data-loading', 'true'));
    expect(within(dialog).getByRole('button', { name: 'Keep reservation' })).toBeDisabled();
    await user.click(submit);

    release();
    expect(await screen.findByText('Reservation cancelled. The table is free again.')).toBeInTheDocument();
    expect(posts).toBe(1);
  });

  it("shows a 422's detail as is and reloads the reservation", async () => {
    const detail = 'Cannot confirm a reservation that has already started (10.12.2099 19:00).';
    const calls = serve(reservation(), {
      status: 422,
      body: { status: 422, title: 'Business rule violated', detail, traceId: 'trace-422' },
    });
    const user = userEvent.setup();
    await openCard();

    await user.click(within(toolbar()!).getByRole('button', { name: 'Confirm' }));

    expect(await screen.findByText(detail)).toBeInTheDocument();
    expect(screen.getByText('Could not confirm the reservation')).toBeInTheDocument();
    expect(screen.getByText('Trace id: trace-422')).toBeInTheDocument();
    await waitFor(() => expect(calls.get).toBe(2));
    expect(status()).toHaveTextContent('Created');
  });

  it('on a 409 tells the admin the reservation changed elsewhere and reloads it', async () => {
    // Someone else cancelled it in the meantime: the reload shows the new state.
    const calls = serve(reservation({ status: 'Confirmed' }), {
      status: 409,
      body: { status: 409, title: 'Conflict', detail: 'The data was modified by another request.' },
      after: 'Cancelled',
    });
    const user = userEvent.setup();
    await openCard();

    await user.click(within(toolbar()!).getByRole('button', { name: 'Cancel reservation' }));
    const dialog = await screen.findByRole('dialog', { name: 'Cancel this reservation?' });
    await user.click(within(dialog).getByRole('button', { name: 'Cancel reservation' }));

    expect(
      await screen.findByText(
        'This reservation was changed elsewhere at the same time. It has been reloaded; check it and try again.',
      ),
    ).toBeInTheDocument();
    await waitFor(() => expect(calls.get).toBe(2));
    expect(await screen.findByTestId('final-status')).toHaveTextContent('Cancelled · read-only');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('shows a generic message for a server error and does not reload', async () => {
    const calls = serve(reservation(), {
      status: 500,
      body: { status: 500, title: 'Server error', traceId: 'trace-500' },
    });
    const user = userEvent.setup();
    await openCard();

    await user.click(within(toolbar()!).getByRole('button', { name: 'Confirm' }));

    expect(await screen.findByText('The server ran into a problem. Please try again.')).toBeInTheDocument();
    expect(screen.getByText('Trace id: trace-500')).toBeInTheDocument();
    expect(calls.get).toBe(1);
    expect(within(toolbar()!).getByRole('button', { name: 'Confirm' })).toBeEnabled();
  });
});
