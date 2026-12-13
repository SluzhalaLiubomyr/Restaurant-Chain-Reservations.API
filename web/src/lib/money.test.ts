import { describe, expect, it } from 'vitest';
import { formatUah } from './money';

describe('formatUah', () => {
  it.each([
    [0, '0.00 UAH'],
    [185, '185.00 UAH'],
    [185.5, '185.50 UAH'],
    [1234.56, '1,234.56 UAH'],
    [1000000, '1,000,000.00 UAH'],
    [0.1 + 0.2, '0.30 UAH'],
  ])('formats %d as %s', (amount, expected) => {
    expect(formatUah(amount)).toBe(expected);
  });

  it('shows a negative amount with a minus sign', () => {
    expect(formatUah(-41.5)).toBe('-41.50 UAH');
  });
});
