/**
 * UI-side mirrors of the order rules. The server stays the authority: these only decide what to
 * show and disable.
 */

export const MIN_QUANTITY = 1;
export const MAX_QUANTITY = 1000;

type OrderLike = { status: 'Open' | 'Closed'; items: readonly unknown[] };

/** Lines can be added, changed and removed only while the order is open. */
export function canEditOrder(order: OrderLike): boolean {
  return order.status === 'Open';
}

/** A quantity the API accepts: a whole number from 1 to 1000. */
export function isValidQuantity(value: unknown): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= MIN_QUANTITY && value <= MAX_QUANTITY;
}

/**
 * Reads a typed quantity. Returns the number, or null when it isn't a whole number from 1 to 1000
 * (empty, decimal, zero, negative or too large).
 */
export function parseQuantity(input: string | number): number | null {
  const text = String(input).trim();
  if (!/^\d+$/.test(text)) return null;
  const value = Number(text);
  return isValidQuantity(value) ? value : null;
}

/** Whether the − and + buttons can move the quantity (they never leave 1–1000). */
export function quantityStepAllowed(quantity: number, step: -1 | 1): boolean {
  return isValidQuantity(quantity + step);
}
