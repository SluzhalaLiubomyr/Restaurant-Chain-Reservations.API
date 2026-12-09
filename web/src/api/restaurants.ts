import { apiClient, unwrap } from './client';
import type { components } from './schema';

export type Restaurant = components['schemas']['RestaurantResponse'];

export function listRestaurants(signal?: AbortSignal): Promise<Restaurant[]> {
  return unwrap(apiClient.GET('/restaurants', { signal })).then((list) => [...list]);
}

export function getRestaurant(id: number, signal?: AbortSignal): Promise<Restaurant> {
  return unwrap(apiClient.GET('/restaurants/{id}', { params: { path: { id } }, signal }));
}
