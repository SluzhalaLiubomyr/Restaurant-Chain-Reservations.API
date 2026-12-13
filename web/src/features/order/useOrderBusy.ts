import { useIsMutating } from '@tanstack/react-query';

/** Mutation key of one kind of change to an order. All share the `['orders', id]` prefix. */
export const orderMutationKey = (orderId: number, kind: 'change' | 'waiter' | 'close') =>
  ['orders', orderId, kind] as const;

/**
 * True while any change to the order is in flight (a line, the waiter or closing), so every control of
 * the order can be disabled and the same or a conflicting change can't be sent twice.
 */
export function useOrderBusy(orderId: number): boolean {
  return useIsMutating({ mutationKey: ['orders', orderId] }) > 0;
}
