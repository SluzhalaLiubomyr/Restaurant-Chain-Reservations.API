import { useMutation, useQueryClient } from '@tanstack/react-query';
import { addOrderItem, changeOrderItemQuantity, removeOrderItem, type Order } from '../../api/orders';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import { notifyError } from '../../components/notifyError';
import { orderMutationKey } from './useOrderBusy';

/** One change to an open order's lines. */
export type OrderChange =
  | { kind: 'add'; menuItemId: number }
  | { kind: 'quantity'; itemId: number; quantity: number }
  | { kind: 'remove'; itemId: number };

export const ORDER_CONFLICT_MESSAGE =
  'The order was changed elsewhere at the same time. It has been reloaded; please redo your change.';

const errorTitles: Record<OrderChange['kind'], string> = {
  add: 'Could not add the dish',
  quantity: 'Could not change the quantity',
  remove: 'Could not remove the dish',
};

function send(orderId: number, change: OrderChange): Promise<Order> {
  switch (change.kind) {
    case 'add':
      return addOrderItem(orderId, change.menuItemId, 1);
    case 'quantity':
      return changeOrderItemQuantity(orderId, change.itemId, change.quantity);
    case 'remove':
      return removeOrderItem(orderId, change.itemId);
  }
}

/**
 * Changes an open order's lines. Every change returns the whole order, which is written straight into
 * the cache (no refetch). One mutation serves all kinds of change, so `isPending` covers any change in flight.
 * On a 409 (changed elsewhere), 404 (line or order gone) or 422 (e.g. closed elsewhere, dish withdrawn)
 * the order is reloaded so the admin sees what is there now.
 */
export function useOrderChanges(order: Order) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationKey: orderMutationKey(order.id, 'change'),
    mutationFn: (change: OrderChange) => send(order.id, change),
    onSuccess: (updated) => {
      queryClient.setQueryData(queryKeys.order(updated.id), updated);
    },
    onError: (error, change) => {
      notifyError(error, { title: errorTitles[change.kind], conflictMessage: ORDER_CONFLICT_MESSAGE });
      if (!isApiError(error) || error.isServerOrNetwork || error.isValidation) return;
      void queryClient.invalidateQueries({ queryKey: queryKeys.order(order.id) });
      if (error.isBusinessRule && change.kind === 'add') {
        void queryClient.invalidateQueries({ queryKey: queryKeys.availableMenu(order.restaurantId) });
      }
    },
  });
}
