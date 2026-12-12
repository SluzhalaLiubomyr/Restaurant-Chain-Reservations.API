import { describe, expect, it } from 'vitest';
import type { ReservationStatus } from '../api/reservations';
import {
  availableReservationActions,
  canCancel,
  canConfirm,
  canEdit,
  canMarkNoShow,
  hasStarted,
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
