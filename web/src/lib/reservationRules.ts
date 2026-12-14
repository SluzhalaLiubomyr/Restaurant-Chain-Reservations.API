/**
 * UI mirror of the domain's reservation lifecycle (rule 5). These pure functions only decide what the
 * card shows and enables; the server stays the authority and answers a 422 when a rule is broken.
 *
 * - Confirm: Created, before the start.
 * - Cancel: Created or Confirmed, before the start, without an order.
 * - No-show: Created or Confirmed, at or after the start, without an order.
 * - Edit (table, start, duration, guests): Created or Confirmed, before the start, without an order.
 * - Open an order: Confirmed, on the reservation's opening day (before or after the start), without an order.
 *   Past midnight, until closing, still counts as the evening before.
 *
 * "Before the start" means Kyiv now < startsAt; at exactly startsAt the reservation has started.
 */
import type { ReservationStatus } from '../api/reservations';
import {
  compareLocalDateTimes,
  datePart,
  openingDayOf,
  type IsoDate,
  type LocalDateTime,
  type OpeningHours,
} from './time';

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

/**
 * The opening day a moment belongs to, the same rule as the API's `Restaurant.OpeningDayOf`: at a restaurant
 * that closes after midnight, the small hours before closing count as the evening before. Without the hours
 * (the restaurant isn't loaded yet), the calendar date; the server still has the final say.
 */
export function openingDateOf(moment: LocalDateTime, hours: OpeningHours | undefined): IsoDate {
  return hours ? openingDayOf(moment, hours).date : datePart(moment);
}

/**
 * Why an order can't be opened right now, or null when it can (rule 6):
 * - `hasOrder`: the reservation already has one.
 * - `final`: the reservation is Completed, Cancelled or NoShow.
 * - `notConfirmed`: it is still Created and must be confirmed first.
 * - `beforeDay` / `afterDay`: today (Kyiv) is not the restaurant's opening day the reservation starts in
 *   (see {@link openingDateOf}).
 */
export type OpenOrderBlocker = 'hasOrder' | 'final' | 'notConfirmed' | 'beforeDay' | 'afterDay';

export function openOrderBlocker(
  r: ReservationFacts,
  now: LocalDateTime,
  hours?: OpeningHours,
): OpenOrderBlocker | null {
  if (r.orderId !== null) return 'hasOrder';
  if (r.status === 'Created') return 'notConfirmed';
  if (r.status !== 'Confirmed') return 'final';
  const today = openingDateOf(now, hours);
  const day = openingDateOf(r.startsAt, hours);
  if (today < day) return 'beforeDay';
  if (today > day) return 'afterDay';
  return null;
}

/** Whether an order can be opened now: Confirmed, today (Kyiv) is its opening day, and no order yet. */
export function canOpenOrder(r: ReservationFacts, now: LocalDateTime, hours?: OpeningHours): boolean {
  return openOrderBlocker(r, now, hours) === null;
}
