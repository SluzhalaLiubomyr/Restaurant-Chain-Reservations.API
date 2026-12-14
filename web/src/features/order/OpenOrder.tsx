import { useState } from 'react';
import { Button, Group, Modal, Stack, Text } from '@mantine/core';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { openOrder } from '../../api/orders';
import { getRestaurant } from '../../api/restaurants';
import type { Reservation } from '../../api/reservations';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import { notifyError, notifySuccess } from '../../components/notifyError';
import { openingDateOf, openOrderBlocker, type OpenOrderBlocker } from '../../lib/reservationRules';
import { datePart, formatDate, type OpeningHours } from '../../lib/time';
import { useKyivNow } from '../../lib/useKyivNow';
import { statusLabel } from '../reservations/StatusBadge';
import { WaiterSelect } from './WaiterSelect';

const CONFLICT_MESSAGE =
  'An order was just opened for this reservation elsewhere. The reservation has been reloaded.';

/**
 * Why "Open order" is disabled, in words the admin can act on. The day is the restaurant's opening day, so a
 * booking past midnight at a late-closing restaurant names the evening it belongs to.
 */
export function openOrderReason(
  blocker: Exclude<OpenOrderBlocker, 'hasOrder'>,
  r: Reservation,
  hours?: OpeningHours,
): string {
  const openingDate = openingDateOf(r.startsAt, hours);
  const day =
    openingDate === datePart(r.startsAt)
      ? formatDate(openingDate)
      : `${formatDate(openingDate)} (an after-midnight booking belongs to the evening before)`;
  switch (blocker) {
    case 'notConfirmed':
      return 'Confirm the reservation first: an order can be opened only for a Confirmed reservation.';
    case 'final':
      return `This reservation is ${statusLabel(r.status).toLowerCase()}, so an order can no longer be opened.`;
    case 'beforeDay':
      return `An order can be opened only on the day of the reservation, ${day}.`;
    case 'afterDay':
      return `The day of the reservation, ${day}, has passed. An order could be opened only on that day.`;
  }
}

/**
 * The order section of a reservation without an order: "Open order" when the rules allow it, otherwise
 * disabled with the reason. Opening asks for one of the restaurant's waiters.
 */
export function OpenOrder({ reservation }: { reservation: Reservation }) {
  const now = useKyivNow();
  const queryClient = useQueryClient();
  // Usually already loaded by the reservation card; its hours decide which opening day "now" is.
  const restaurant = useQuery({
    queryKey: queryKeys.restaurant(reservation.restaurantId),
    queryFn: ({ signal }) => getRestaurant(reservation.restaurantId, signal),
  });
  const hours = restaurant.data;
  const [asking, setAsking] = useState(false);
  const [waiterId, setWaiterId] = useState<number | null>(null);
  const [waiterError, setWaiterError] = useState<string | undefined>();

  const mutation = useMutation({
    mutationFn: (waiter: number) => openOrder(reservation.id, waiter),
    onSuccess: (order) => {
      queryClient.setQueryData(queryKeys.order(order.id), order);
      queryClient.setQueryData<Reservation>(queryKeys.reservation(reservation.id), (r) =>
        r ? { ...r, orderId: order.id } : r,
      );
      setAsking(false);
      notifySuccess(`Order #${order.id} opened.`);
    },
    onError: (error) => {
      if (isApiError(error) && error.isValidation && error.fieldErrors.waiterId) {
        setWaiterError(error.fieldErrors.waiterId.join(' '));
        return;
      }
      notifyError(error, { title: 'Could not open the order', conflictMessage: CONFLICT_MESSAGE });
      // A 409 or 404 means the reservation changed under us: close the dialog and show what is there now.
      // A 422 (e.g. the waiter moved to another branch) keeps it open, so another waiter can be picked.
      if (isApiError(error) && (error.isConflict || error.isNotFound)) setAsking(false);
    },
    onSettled: (_data, error) => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.reservationLists() });
      if (error === null || (isApiError(error) && !error.isServerOrNetwork)) {
        void queryClient.invalidateQueries({ queryKey: queryKeys.reservation(reservation.id) });
      }
      if (isApiError(error) && error.isBusinessRule) {
        void queryClient.invalidateQueries({ queryKey: queryKeys.waiters(reservation.restaurantId) });
      }
    },
  });

  const blocker = openOrderBlocker(reservation, now, hours);
  if (blocker === 'hasOrder') return null;
  const busy = mutation.isPending;

  const start = () => {
    setWaiterId(null);
    setWaiterError(undefined);
    setAsking(true);
  };
  const submit = () => {
    if (busy) return;
    if (waiterId === null) {
      setWaiterError('Choose the waiter who will serve the table.');
      return;
    }
    mutation.mutate(waiterId);
  };

  return (
    <Stack gap="sm" mt="xs">
      <Text size="sm" c="dimmed">
        No order has been opened for this reservation yet.
      </Text>
      <Group>
        <Button onClick={start} disabled={blocker !== null} aria-describedby={blocker ? 'open-order-reason' : undefined}>
          Open order
        </Button>
      </Group>
      {blocker !== null && (
        <Text size="sm" c="orange.8" id="open-order-reason" data-testid="open-order-reason">
          {openOrderReason(blocker, reservation, hours)}
        </Text>
      )}

      <Modal
        opened={asking}
        onClose={() => !busy && setAsking(false)}
        title="Open order"
        closeOnClickOutside={!busy}
        closeOnEscape={!busy}
        withCloseButton={!busy}
        centered
      >
        <Stack>
          <Text size="sm">
            Table #{reservation.tableNumber}, {reservation.customerName}. Who will serve the table?
          </Text>
          <WaiterSelect
            restaurantId={reservation.restaurantId}
            value={waiterId}
            onChange={(id) => {
              setWaiterId(id);
              setWaiterError(undefined);
            }}
            disabled={busy}
            error={waiterError}
          />
          <Group justify="flex-end">
            <Button variant="default" onClick={() => setAsking(false)} disabled={busy}>
              Back
            </Button>
            <Button loading={busy} onClick={submit}>
              Open order
            </Button>
          </Group>
        </Stack>
      </Modal>
    </Stack>
  );
}
