import { apiClient, unwrap } from './client';
import type { components } from './schema';

export type Order = components['schemas']['OrderResponse'];
export type OrderStatus = components['schemas']['OrderStatus'];

/**
 * The reservation's order. 404 both when the reservation is unknown and when it has no order yet;
 * the problem detail tells the two apart.
 */
export function getReservationOrder(reservationId: number, signal?: AbortSignal): Promise<Order> {
  return unwrap(apiClient.GET('/reservations/{reservationId}/order', { params: { path: { reservationId } }, signal }));
}

/**
 * Opens the order for a Confirmed reservation on its day, served by a waiter of its restaurant (422 otherwise).
 * The loyalty discount is decided now and never recalculated. 409 when another request opened one first.
 */
export function openOrder(reservationId: number, waiterId: number): Promise<Order> {
  return unwrap(
    apiClient.POST('/reservations/{reservationId}/order', { params: { path: { reservationId } }, body: { waiterId } }),
  );
}

export type OrderItem = components['schemas']['OrderItemResponse'];

/**
 * Adds portions of an available dish of the order's restaurant and returns the updated order. A dish
 * already in the order is added to its line (at the price it was first added at), so there is one line per dish.
 */
export function addOrderItem(orderId: number, menuItemId: number, quantity: number): Promise<Order> {
  return unwrap(
    apiClient.POST('/orders/{id}/items', { params: { path: { id: orderId } }, body: { menuItemId, quantity } }),
  );
}

/** Sets a line's quantity (1–1000) and returns the updated order. The line keeps its locked unit price. */
export function changeOrderItemQuantity(orderId: number, itemId: number, quantity: number): Promise<Order> {
  return unwrap(
    apiClient.PATCH('/orders/{id}/items/{itemId}', { params: { path: { id: orderId, itemId } }, body: { quantity } }),
  );
}

/** Removes a line and returns the updated order. */
export function removeOrderItem(orderId: number, itemId: number): Promise<Order> {
  return unwrap(apiClient.DELETE('/orders/{id}/items/{itemId}', { params: { path: { id: orderId, itemId } } }));
}
