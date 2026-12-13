import { describe, expect, it } from 'vitest';
import {
  canChangeWaiter,
  canCloseOrder,
  canEditOrder,
  closeOrderBlocker,
  isValidQuantity,
  MAX_QUANTITY,
  MIN_QUANTITY,
  parseQuantity,
  quantityStepAllowed,
} from './orderRules';

describe('canEditOrder', () => {
  it('allows changes to an open order', () => {
    expect(canEditOrder({ status: 'Open', items: [] })).toBe(true);
  });
  it('forbids changes to a closed order', () => {
    expect(canEditOrder({ status: 'Closed', items: [{}] })).toBe(false);
  });
});

describe('isValidQuantity', () => {
  it.each([1, 2, 999, 1000])('accepts %d', (q) => expect(isValidQuantity(q)).toBe(true));
  it.each([0, -1, 1001, 1.5, Number.NaN, Number.POSITIVE_INFINITY, '5', null])('rejects %s', (q) =>
    expect(isValidQuantity(q)).toBe(false),
  );
  it('uses the API bounds', () => {
    expect([MIN_QUANTITY, MAX_QUANTITY]).toEqual([1, 1000]);
  });
});

describe('parseQuantity', () => {
  it.each([
    ['1', 1],
    [' 12 ', 12],
    ['1000', 1000],
    [7, 7],
    ['007', 7],
  ])('reads %j as %d', (input, expected) => expect(parseQuantity(input)).toBe(expected));

  it.each(['', '  ', '0', '-3', '1001', '2.5', '1e3', 'abc', '5 portions', 2.5])('rejects %j', (input) =>
    expect(parseQuantity(input)).toBeNull(),
  );
});

describe('quantityStepAllowed', () => {
  it('stops − at 1', () => {
    expect(quantityStepAllowed(1, -1)).toBe(false);
    expect(quantityStepAllowed(2, -1)).toBe(true);
  });
  it('stops + at 1000', () => {
    expect(quantityStepAllowed(1000, 1)).toBe(false);
    expect(quantityStepAllowed(999, 1)).toBe(true);
  });
});

describe('closeOrderBlocker / canCloseOrder', () => {
  it('allows closing an open order with at least one line', () => {
    expect(closeOrderBlocker({ status: 'Open', items: [{}] })).toBeNull();
    expect(canCloseOrder({ status: 'Open', items: [{}, {}] })).toBe(true);
  });
  it('blocks closing an open order with no lines', () => {
    expect(closeOrderBlocker({ status: 'Open', items: [] })).toBe('noLines');
    expect(canCloseOrder({ status: 'Open', items: [] })).toBe(false);
  });
  it('blocks closing an order that is already closed, with or without lines', () => {
    expect(closeOrderBlocker({ status: 'Closed', items: [{}] })).toBe('closed');
    expect(closeOrderBlocker({ status: 'Closed', items: [] })).toBe('closed');
    expect(canCloseOrder({ status: 'Closed', items: [{}] })).toBe(false);
  });
});

describe('canChangeWaiter', () => {
  it('allows changing the waiter of an open order, even without lines', () => {
    expect(canChangeWaiter({ status: 'Open', items: [] })).toBe(true);
  });
  it('forbids changing the waiter of a closed order', () => {
    expect(canChangeWaiter({ status: 'Closed', items: [{}] })).toBe(false);
  });
});
