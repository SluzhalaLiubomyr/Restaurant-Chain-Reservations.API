import { apiClient, unwrap } from './client';
import type { components } from './schema';

export type ReservationStatus = components['schemas']['ReservationStatus'];
export type ReservationListItem = components['schemas']['ReservationListItem'];
export type ReservationPage = components['schemas']['ReservationListItemPagedResponse'];

export const RESERVATION_STATUSES: readonly ReservationStatus[] = [
  'Created',
  'Confirmed',
  'Completed',
  'Cancelled',
  'NoShow',
];

export type DayReservationsFilter = {
  restaurantId: number;
  /** Kyiv-local day of the start, `YYYY-MM-DD`. */
  date: string;
  status?: ReservationStatus;
  page: number;
  pageSize: number;
};

/** One page of a restaurant's reservations starting on a day, ordered by start time (server-side). */
export function listDayReservations(filter: DayReservationsFilter, signal?: AbortSignal): Promise<ReservationPage> {
  return unwrap(
    apiClient.GET('/reservations', {
      params: {
        query: {
          RestaurantId: filter.restaurantId,
          Date: filter.date,
          Status: filter.status,
          Page: filter.page,
          PageSize: filter.pageSize,
        },
      },
      signal,
    }),
  );
}

export type Reservation = components['schemas']['ReservationResponse'];

/** Completed, Cancelled and NoShow are final: nothing more can be done with the reservation. */
export const FINAL_STATUSES: readonly ReservationStatus[] = ['Completed', 'Cancelled', 'NoShow'];

export function isFinalStatus(status: ReservationStatus): boolean {
  return FINAL_STATUSES.includes(status);
}

/** One reservation with the customer's name, the table number and its order id (null while none is open). */
export function getReservation(id: number, signal?: AbortSignal): Promise<Reservation> {
  return unwrap(apiClient.GET('/reservations/{id}', { params: { path: { id } }, signal }));
}

/** Created → Confirmed, before the start. Returns the updated reservation. */
export function confirmReservation(id: number): Promise<Reservation> {
  return unwrap(apiClient.POST('/reservations/{id}/confirm', { params: { path: { id } } }));
}

/** Created | Confirmed → Cancelled, before the start and without an order. Returns the updated reservation. */
export function cancelReservation(id: number): Promise<Reservation> {
  return unwrap(apiClient.POST('/reservations/{id}/cancel', { params: { path: { id } } }));
}

/** Created | Confirmed → NoShow, at or after the start and without an order. Returns the updated reservation. */
export function markReservationNoShow(id: number): Promise<Reservation> {
  return unwrap(apiClient.POST('/reservations/{id}/no-show', { params: { path: { id } } }));
}

export type NewReservation = {
  customerId: number;
  tableId: number;
  /** Kyiv wall-clock start without an offset, `YYYY-MM-DDTHH:mm:00`. */
  startsAt: string;
  durationMinutes: number;
  guestCount: number;
};

/**
 * Books a table for a customer; the reservation starts as Created. 422 when a business rule is broken
 * (opening hours, seats, booking window, an overlapping booking); 409 when a concurrent request took the slot first.
 */
export function createReservation(body: NewReservation): Promise<Reservation> {
  return unwrap(apiClient.POST('/reservations', { body }));
}

export type ReservationChanges = {
  tableId: number;
  /** Kyiv wall-clock start without an offset, `YYYY-MM-DDTHH:mm:00`. */
  startsAt: string;
  durationMinutes: number;
  guestCount: number;
};

/**
 * Replaces the table, start, duration and guest count; the status is kept. Allowed only while the reservation
 * is Created or Confirmed, has not started and has no order (422 otherwise). The booking rules are checked
 * again, ignoring the reservation's own current slot. 409 when a concurrent request took the slot first.
 */
export function updateReservation(id: number, body: ReservationChanges): Promise<Reservation> {
  return unwrap(apiClient.PUT('/reservations/{id}', { params: { path: { id } }, body }));
}
