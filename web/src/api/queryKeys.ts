import type { AvailableTablesSearch } from './availability';
import type { DayReservationsFilter } from './reservations';

/** TanStack Query keys, built in one place so invalidation stays consistent. */
export const queryKeys = {
  restaurants: () => ['restaurants'] as const,
  restaurant: (id: number) => ['restaurants', id] as const,
  /** Prefix of every reservation list; invalidate this after a reservation changes. */
  reservationLists: () => ['reservations', 'list'] as const,
  dayReservations: (filter: DayReservationsFilter) =>
    [
      'reservations',
      'list',
      { restaurantId: filter.restaurantId, date: filter.date, status: filter.status ?? null, page: filter.page, pageSize: filter.pageSize },
    ] as const,
  reservation: (id: number) => ['reservations', 'detail', id] as const,
  /** The order with this id; order changes write the returned order here. */
  order: (id: number) => ['orders', id] as const,
  /** The restaurant's available menu items, for the order's dish picker. */
  availableMenu: (restaurantId: number) => ['menu', restaurantId, 'available'] as const,
  waiters: (restaurantId: number) => ['employees', 'waiters', restaurantId] as const,
  customerSearch: (search: string) => ['customers', 'search', search] as const,
  availableTables: (search: AvailableTablesSearch) =>
    [
      'availability',
      search.restaurantId,
      {
        startsAt: search.startsAt,
        durationMinutes: search.durationMinutes,
        guests: search.guests,
        excludeReservationId: search.excludeReservationId ?? null,
      },
    ] as const,
};
