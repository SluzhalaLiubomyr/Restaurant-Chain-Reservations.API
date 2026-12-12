import { apiClient, unwrap } from './client';
import type { components } from './schema';

export type Table = components['schemas']['TableResponse'];

export type AvailableTablesSearch = {
  restaurantId: number;
  /** The real start, Kyiv wall-clock, `YYYY-MM-DDTHH:mm:00` (on the next calendar day for an after-midnight slot). */
  startsAt: string;
  durationMinutes: number;
  guests: number;
  /** The reservation being edited: its own current slot is ignored, so it can keep its table. */
  excludeReservationId?: number;
};

/**
 * Tables of the restaurant that can be booked for the slot, ordered by number. Empty when the slot is
 * fully booked, outside opening hours or outside the booking window.
 *
 * The API reads `Date` + `Time` as a calendar date-time and finds the opening it falls in itself,
 * so the real start's own date is sent (for 01:00 after the evening of the 10th, that is the 11th).
 */
export function searchAvailableTables(search: AvailableTablesSearch, signal?: AbortSignal): Promise<Table[]> {
  return unwrap(
    apiClient.GET('/restaurants/{restaurantId}/available-tables', {
      params: {
        path: { restaurantId: search.restaurantId },
        query: {
          Date: search.startsAt.slice(0, 10),
          Time: search.startsAt.slice(11, 16),
          Duration: search.durationMinutes,
          Guests: search.guests,
          ExcludeReservationId: search.excludeReservationId,
        },
      },
      signal,
    }),
  ).then((tables) => [...tables].sort((a, b) => a.number - b.number));
}
