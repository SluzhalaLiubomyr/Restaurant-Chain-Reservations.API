import { apiClient, unwrap } from './client';
import type { components } from './schema';

export type MenuItem = components['schemas']['MenuItemResponse'];

/** The dishes of one restaurant that can be added to orders, ordered by category and name. */
export function listAvailableMenuItems(restaurantId: number, signal?: AbortSignal): Promise<MenuItem[]> {
  return unwrap(
    apiClient.GET('/restaurants/{restaurantId}/menu-items', {
      params: { path: { restaurantId }, query: { isAvailable: true } },
      signal,
    }),
  ).then((list) => [...list]);
}
