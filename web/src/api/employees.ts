import { apiClient, unwrap } from './client';
import type { components } from './schema';

export type Employee = components['schemas']['EmployeeResponse'];

/** The waiters (not managers) of one restaurant, ordered by id. */
export function listWaiters(restaurantId: number, signal?: AbortSignal): Promise<Employee[]> {
  return unwrap(
    apiClient.GET('/employees', { params: { query: { restaurantId, position: 'Waiter' } }, signal }),
  ).then((list) => [...list]);
}
