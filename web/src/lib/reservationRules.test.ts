import { describe, expect, it } from 'vitest';
import type { ReservationStatus } from '../api/reservations';
import {
  availableReservationActions,
  canCancel,
  canConfirm,
  canEdit,
  canMarkNoShow,
  canOpenOrder,
  hasStarted,
  openOrderBlocker,
  type OpenOrderBlocker,
  type ReservationAction,
} from './reservationRules';

const START = '2026-12-10T19:00:00';
const BEFORE = '2026-12-10T18:59:59.999';
const AT = '2026-12-10T19:00:00.000';
const AFTER = '2026-12-10T19:00:00.001';

const times = { before: BEFORE, at: AT, after: AFTER } as const;
type When = keyof typeof times;

/** The expected actions for every status × time × order combination, written out in full. */
const expected: Record<ReservationStatus, Record<When, { noOrder: ReservationAction[]; withOrder: ReservationAction[] }>> = {
  Created: {
    before: { noOrder: ['confirm', 'cancel'], withOrder: ['confirm'] },
    at: { noOrder: ['noShow'], withOrder: [] },
    after: { noOrder: ['noShow'], withOrder: [] },
  },
  Confirmed: {
    before: { noOrder: ['cancel'], withOrder: [] },
    at: { noOrder: ['noShow'], withOrder: [] },
    after: { noOrder: ['noShow'], withOrder: [] },
  },
  Completed: {
    before: { noOrder: [], withOrder: [] },
    at: { noOrder: [], withOrder: [] },
    after: { noOrder: [], withOrder: [] },
  },
  Cancelled: {
    before: { noOrder: [], withOrder: [] },
    at: { noOrder: [], withOrder: [] },
    after: { noOrder: [], withOrder: [] },
  },
  NoShow: {
    before: { noOrder: [], withOrder: [] },
    at: { noOrder: [], withOrder: [] },
    after: { noOrder: [], withOrder: [] },
  },
};

const cases = (Object.keys(expected) as ReservationStatus[]).flatMap((status) =>
  (Object.keys(times) as When[]).flatMap((when) =>
    (['noOrder', 'withOrder'] as const).map((order) => ({
      status,
      when,
      order,
      actions: expected[status][when][order],
    })),
  ),
);

describe('availableReservationActions', () => {
  it.each(cases)('$status, $when the start, $order → $actions', ({ status, when, order, actions }) => {
    const r = { status, startsAt: START, orderId: order === 'withOrder' ? 31 : null };
    const now = times[when];

    expect(availableReservationActions(r, now)).toEqual(actions);
    // Each single rule agrees with the combined list.
    expect(canConfirm(r, now)).toBe(actions.includes('confirm'));
    expect(canCancel(r, now)).toBe(actions.includes('cancel'));
    expect(canMarkNoShow(r, now)).toBe(actions.includes('noShow'));
  });

  it('never offers cancel and no-show together', () => {
    for (const { actions } of cases) {
      expect(actions.includes('cancel') && actions.includes('noShow')).toBe(false);
    }
  });
});

describe('hasStarted', () => {
  it('is false a millisecond before the start, true at the start and after', () => {
    expect(hasStarted({ startsAt: START }, BEFORE)).toBe(false);
    expect(hasStarted({ startsAt: START }, AT)).toBe(true);
    expect(hasStarted({ startsAt: START }, AFTER)).toBe(true);
  });

  it('compares whole dates, not only times of day', () => {
    expect(hasStarted({ startsAt: START }, '2026-12-09T23:59:59')).toBe(false);
    expect(hasStarted({ startsAt: START }, '2026-12-11T00:00:00')).toBe(true);
    expect(hasStarted({ startsAt: '2027-01-01T00:30:00' }, '2026-12-31T23:59:00')).toBe(false);
  });

  it('accepts a start with a seconds fraction or without seconds', () => {
    expect(hasStarted({ startsAt: '2026-12-10T19:00:00.5' }, '2026-12-10T19:00:00.400')).toBe(false);
    expect(hasStarted({ startsAt: '2026-12-10T19:00:00.5' }, '2026-12-10T19:00:00.500')).toBe(true);
    expect(hasStarted({ startsAt: '2026-12-10T19:00' }, AT)).toBe(true);
  });
});

describe('canEdit', () => {
  /** Whether editing is allowed, for every status × time × order combination, written out in full. */
  const editable: Record<ReservationStatus, Record<When, { noOrder: boolean; withOrder: boolean }>> = {
    Created: {
      before: { noOrder: true, withOrder: false },
      at: { noOrder: false, withOrder: false },
      after: { noOrder: false, withOrder: false },
    },
    Confirmed: {
      before: { noOrder: true, withOrder: false },
      at: { noOrder: false, withOrder: false },
      after: { noOrder: false, withOrder: false },
    },
    Completed: {
      before: { noOrder: false, withOrder: false },
      at: { noOrder: false, withOrder: false },
      after: { noOrder: false, withOrder: false },
    },
    Cancelled: {
      before: { noOrder: false, withOrder: false },
      at: { noOrder: false, withOrder: false },
      after: { noOrder: false, withOrder: false },
    },
    NoShow: {
      before: { noOrder: false, withOrder: false },
      at: { noOrder: false, withOrder: false },
      after: { noOrder: false, withOrder: false },
    },
  };

  const editCases = (Object.keys(editable) as ReservationStatus[]).flatMap((status) =>
    (Object.keys(times) as When[]).flatMap((when) =>
      (['noOrder', 'withOrder'] as const).map((order) => ({ status, when, order, allowed: editable[status][when][order] })),
    ),
  );

  it.each(editCases)('$status, $when the start, $order → $allowed', ({ status, when, order, allowed }) => {
    const r = { status, startsAt: START, orderId: order === 'withOrder' ? 31 : null };
    expect(canEdit(r, times[when])).toBe(allowed);
  });
});

describe('canOpenOrder / openOrderBlocker', () => {
  // START is 2026-12-10T19:00. The order can be opened all day on the 10th, before and after the start.
  const moments = {
    dayBefore: '2026-12-09T23:59:59.999',
    dayStart: '2026-12-10T00:00:00.000',
    beforeStart: BEFORE,
    atStart: AT,
    afterStart: AFTER,
    dayEnd: '2026-12-10T23:59:59.999',
    dayAfter: '2026-12-11T00:00:00.000',
  } as const;
  type Moment = keyof typeof moments;

  const confirmed: Record<Moment, OpenOrderBlocker | null> = {
    dayBefore: 'beforeDay',
    dayStart: null,
    beforeStart: null,
    atStart: null,
    afterStart: null,
    dayEnd: null,
    dayAfter: 'afterDay',
  };

  /** The blocker for every status × moment × order combination. */
  const expected: Record<ReservationStatus, { noOrder: (m: Moment) => OpenOrderBlocker | null; withOrder: OpenOrderBlocker }> = {
    Created: { noOrder: () => 'notConfirmed', withOrder: 'hasOrder' },
    Confirmed: { noOrder: (m) => confirmed[m], withOrder: 'hasOrder' },
    Completed: { noOrder: () => 'final', withOrder: 'hasOrder' },
    Cancelled: { noOrder: () => 'final', withOrder: 'hasOrder' },
    NoShow: { noOrder: () => 'final', withOrder: 'hasOrder' },
  };

  const openCases = (Object.keys(expected) as ReservationStatus[]).flatMap((status) =>
    (Object.keys(moments) as Moment[]).flatMap((moment) =>
      (['noOrder', 'withOrder'] as const).map((order) => ({
        status,
        moment,
        order,
        blocker: order === 'withOrder' ? expected[status].withOrder : expected[status].noOrder(moment),
      })),
    ),
  );

  it.each(openCases)('$status, $moment, $order → $blocker', ({ status, moment, order, blocker }) => {
    const r = { status, startsAt: START, orderId: order === 'withOrder' ? 31 : null };

    expect(openOrderBlocker(r, moments[moment])).toBe(blocker);
    expect(canOpenOrder(r, moments[moment])).toBe(blocker === null);
  });

  it.each([
    ['2026-12-09T23:00:00', 'beforeDay'],
    ['2026-12-10T01:59:00', 'beforeDay'], // still the 9th's opening
    ['2026-12-10T17:00:00', null],
    ['2026-12-10T23:50:00', null], // refused when calendar days were compared
    ['2026-12-11T00:30:00', null],
    ['2026-12-11T01:59:00', null],
    ['2026-12-11T02:00:00', 'afterDay'], // closed: the evening is over
  ] as const)(
    'at an 18:00–02:00 restaurant, a 00:30 start on the 11th opens on the 10th: now %s → %s',
    (now, blocker) => {
      const hours = { openTime: '18:00:00', closeTime: '02:00:00', closesAfterMidnight: true };
      const r = { status: 'Confirmed' as const, startsAt: '2026-12-11T00:30:00', orderId: null };

      expect(openOrderBlocker(r, now, hours)).toBe(blocker);
    },
  );

  it('without the restaurant hours, uses the calendar day of the start', () => {
    const r = { status: 'Confirmed' as const, startsAt: '2026-12-11T01:00:00', orderId: null };

    expect(openOrderBlocker(r, '2026-12-10T23:30:00')).toBe('beforeDay');
    expect(openOrderBlocker(r, '2026-12-11T00:30:00')).toBeNull();
  });

  it('compares across month and year ends', () => {
    const r = { status: 'Confirmed' as const, startsAt: '2027-01-01T12:00:00', orderId: null };

    expect(openOrderBlocker(r, '2026-12-31T12:00:00')).toBe('beforeDay');
    expect(openOrderBlocker(r, '2027-01-02T00:00:00')).toBe('afterDay');
  });
});
