/**
 * UI mirror of the domain's reservation lifecycle (rule 5). These pure functions only decide what the
 * card shows and enables; the server stays the authority and answers a 422 when a rule is broken.
 *
 * - Confirm: Created, before the start.
 * - Cancel: Created or Confirmed, before the start, without an order.
 * - No-show: Created or Confirmed, at or after the start, without an order.
 * - Edit (table, start, duration, guests): Created or Confirmed, before the start, without an order.
 *
 * "Before the start" means Kyiv now < startsAt; at exactly startsAt the reservation has started.
 */
import type { ReservationStatus } from '../api/reservations';
import { compareLocalDateTimes, type LocalDateTime } from './time';

export type ReservationFacts = {
  status: ReservationStatus;
  /** Kyiv local start, `YYYY-MM-DDTHH:mm:ss`. */
  startsAt: LocalDateTime;
  /** The reservation's order id, null while none has been opened. */
  orderId: number | null;
};

export type ReservationAction = 'confirm' | 'cancel' | 'noShow';

/** All actions, in the order the card shows them. */
export const RESERVATION_ACTIONS: readonly ReservationAction[] = ['confirm', 'cancel', 'noShow'];

/** True once Kyiv `now` has reached the start (the start instant itself counts as started). */
export function hasStarted(r: Pick<ReservationFacts, 'startsAt'>, now: LocalDateTime): boolean {
  return compareLocalDateTimes(now, r.startsAt) >= 0;
}

function isActive(status: ReservationStatus) {
  return status === 'Created' || status === 'Confirmed';
}

export function canConfirm(r: ReservationFacts, now: LocalDateTime): boolean {
  return r.status === 'Created' && !hasStarted(r, now);
}

export function canCancel(r: ReservationFacts, now: LocalDateTime): boolean {
  return isActive(r.status) && !hasStarted(r, now) && r.orderId === null;
}

export function canMarkNoShow(r: ReservationFacts, now: LocalDateTime): boolean {
  return isActive(r.status) && hasStarted(r, now) && r.orderId === null;
}

const rules: Record<ReservationAction, (r: ReservationFacts, now: LocalDateTime) => boolean> = {
  confirm: canConfirm,
  cancel: canCancel,
  noShow: canMarkNoShow,
};

/** The status actions allowed right now, in display order. Empty for final statuses. */
export function availableReservationActions(r: ReservationFacts, now: LocalDateTime): ReservationAction[] {
  return RESERVATION_ACTIONS.filter((action) => rules[action](r, now));
}

/** Whether the table, start, duration and guest count can still be changed. */
export function canEdit(r: ReservationFacts, now: LocalDateTime): boolean {
  return isActive(r.status) && !hasStarted(r, now) && r.orderId === null;
}
