import { useState } from 'react';
import { Button, Group, Modal, Stack, Text } from '@mantine/core';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { changeOrderWaiter, closeOrder, type Order } from '../../api/orders';
import type { Reservation } from '../../api/reservations';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import { notifyError, notifySuccess } from '../../components/notifyError';
import { formatUah } from '../../lib/money';
import { canChangeWaiter, closeOrderBlocker } from '../../lib/orderRules';
import { ORDER_CONFLICT_MESSAGE } from './useOrderChanges';
import { orderMutationKey, useOrderBusy } from './useOrderBusy';
import { useWaiters } from './useWaiters';
import { WaiterSelect } from './WaiterSelect';

const NO_LINES_REASON = 'Add at least one dish before closing the order.';

/**
 * The open order's own actions: hand it to another waiter, and close it. Rendered only while the order
 * is open. Every button is disabled while any change to the order is in flight.
 */
export function OrderControls({ order, reloading }: { order: Order; reloading: boolean }) {
  const busy = useOrderBusy(order.id) || reloading;
  const [changingWaiter, setChangingWaiter] = useState(false);
  // Bumped on every opening so the waiter dialog starts again from the current waiter.
  const [waiterDialogKey, setWaiterDialogKey] = useState(0);
  const [closing, setClosing] = useState(false);

  if (!canChangeWaiter(order)) return null;
  const closeBlocker = closeOrderBlocker(order);

  return (
    <Stack gap={4}>
      <Group gap="sm" role="toolbar" aria-label="Order actions">
        <Button
          variant="default"
          onClick={() => {
            setWaiterDialogKey((k) => k + 1);
            setChangingWaiter(true);
          }}
          disabled={busy}
        >
          Change waiter
        </Button>
        <Button
          color="green"
          onClick={() => setClosing(true)}
          disabled={busy || closeBlocker !== null}
          aria-describedby={closeBlocker === 'noLines' ? 'close-order-reason' : undefined}
        >
          Close order
        </Button>
      </Group>
      {closeBlocker === 'noLines' && (
        <Text size="sm" c="dimmed" id="close-order-reason" data-testid="close-order-reason">
          {NO_LINES_REASON}
        </Text>
      )}
      <ChangeWaiterDialog
        key={waiterDialogKey}
        order={order}
        opened={changingWaiter}
        onDone={() => setChangingWaiter(false)}
      />
      <CloseOrderDialog order={order} opened={closing} onDone={() => setClosing(false)} />
    </Stack>
  );
}

function ChangeWaiterDialog({ order, opened, onDone }: { order: Order; opened: boolean; onDone: () => void }) {
  const queryClient = useQueryClient();
  const waiters = useWaiters(order.restaurantId);
  const [waiterId, setWaiterId] = useState<number | null>(order.waiterId);
  const [waiterError, setWaiterError] = useState<string | undefined>();

  const mutation = useMutation({
    mutationKey: orderMutationKey(order.id, 'waiter'),
    mutationFn: (waiter: number) => changeOrderWaiter(order.id, waiter),
    onSuccess: (updated) => {
      queryClient.setQueryData(queryKeys.order(updated.id), updated);
      const name = waiters.data?.find((w) => w.id === updated.waiterId)?.name;
      notifySuccess(name ? `${name} now serves order #${updated.id}.` : `The waiter of order #${updated.id} was changed.`);
      onDone();
    },
    onError: (error) => {
      if (isApiError(error) && error.isValidation && error.fieldErrors.waiterId) {
        setWaiterError(error.fieldErrors.waiterId.join(' '));
        return;
      }
      notifyError(error, { title: 'Could not change the waiter', conflictMessage: ORDER_CONFLICT_MESSAGE });
      if (!isApiError(error) || error.isServerOrNetwork) return;
      void queryClient.invalidateQueries({ queryKey: queryKeys.order(order.id) });
      if (error.isBusinessRule) {
        // E.g. the waiter moved to another branch: refresh the list so another one can be picked.
        void queryClient.invalidateQueries({ queryKey: queryKeys.waiters(order.restaurantId) });
      }
      // A 409 or 404 means the order changed under us: close the dialog and show what is there now.
      if (error.isConflict || error.isNotFound) onDone();
    },
  });
  const busy = mutation.isPending;

  const submit = () => {
    if (busy) return;
    if (waiterId === null) {
      setWaiterError('Choose the waiter who will serve the table.');
      return;
    }
    if (waiterId === order.waiterId) {
      setWaiterError('This waiter already serves the order. Choose another one.');
      return;
    }
    mutation.mutate(waiterId);
  };

  return (
    <Modal
      opened={opened}
      onClose={() => !busy && onDone()}
      title="Change waiter"
      closeOnClickOutside={!busy}
      closeOnEscape={!busy}
      withCloseButton={!busy}
      centered
    >
      <Stack>
        <Text size="sm">Who will serve the table from now on?</Text>
        <WaiterSelect
          restaurantId={order.restaurantId}
          value={waiterId}
          onChange={(id) => {
            setWaiterId(id);
            setWaiterError(undefined);
          }}
          disabled={busy}
          error={waiterError}
        />
        <Group justify="flex-end">
          <Button variant="default" onClick={onDone} disabled={busy}>
            Back
          </Button>
          <Button loading={busy} onClick={submit}>
            Change waiter
          </Button>
        </Group>
      </Stack>
    </Modal>
  );
}

function CloseOrderDialog({ order, opened, onDone }: { order: Order; opened: boolean; onDone: () => void }) {
  const queryClient = useQueryClient();

  const mutation = useMutation({
    mutationKey: orderMutationKey(order.id, 'close'),
    mutationFn: () => closeOrder(order.id),
    onSuccess: (closed) => {
      queryClient.setQueryData(queryKeys.order(closed.id), closed);
      // Closing completes the reservation on the server; show it at once, then confirm with a reload.
      queryClient.setQueryData<Reservation>(queryKeys.reservation(closed.reservationId), (r) =>
        r ? { ...r, status: 'Completed' } : r,
      );
      notifySuccess(`Order #${closed.id} closed. The reservation is completed.`);
      onDone();
    },
    onError: (error) => {
      notifyError(error, { title: 'Could not close the order', conflictMessage: ORDER_CONFLICT_MESSAGE });
      if (!isApiError(error) || error.isServerOrNetwork) return;
      // 409, 404 or 422 (e.g. closed or emptied elsewhere): show the order and reservation as they are now.
      void queryClient.invalidateQueries({ queryKey: queryKeys.order(order.id) });
      void queryClient.invalidateQueries({ queryKey: queryKeys.reservation(order.reservationId) });
      onDone();
    },
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.reservationLists() });
    },
  });
  const busy = mutation.isPending;

  return (
    <Modal
      opened={opened}
      onClose={() => !busy && onDone()}
      title="Close order"
      closeOnClickOutside={!busy}
      closeOnEscape={!busy}
      withCloseButton={!busy}
      centered
    >
      <Stack>
        <Text size="sm">
          Close order #{order.id} with a total of <strong>{formatUah(order.total)}</strong>?
        </Text>
        <Text size="sm" c="dimmed">
          The bill becomes final and the reservation becomes Completed. Nothing can be changed afterwards.
        </Text>
        <Group justify="flex-end">
          <Button variant="default" onClick={onDone} disabled={busy}>
            Back
          </Button>
          <Button color="green" loading={busy} onClick={() => !busy && mutation.mutate()}>
            Close order
          </Button>
        </Group>
      </Stack>
    </Modal>
  );
}
