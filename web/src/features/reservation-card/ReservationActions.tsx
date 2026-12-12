import { useState } from 'react';
import { Button, Group, Modal, Text } from '@mantine/core';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router';
import {
  cancelReservation,
  confirmReservation,
  markReservationNoShow,
  type Reservation,
} from '../../api/reservations';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import { notifyError, notifySuccess } from '../../components/notifyError';
import { availableReservationActions, canEdit, type ReservationAction } from '../../lib/reservationRules';
import { formatDate, formatTime, datePart } from '../../lib/time';
import { useKyivNow } from '../../lib/useKyivNow';

type ActionSpec = {
  label: string;
  color: string;
  variant: 'filled' | 'light' | 'outline';
  run: (id: number) => Promise<Reservation>;
  done: string;
  failed: string;
  /** Destructive actions ask first. */
  confirm?: { title: string; body: (r: Reservation) => string; button: string };
};

const actions: Record<ReservationAction, ActionSpec> = {
  confirm: {
    label: 'Confirm',
    color: 'blue',
    variant: 'filled',
    run: confirmReservation,
    done: 'Reservation confirmed.',
    failed: 'Could not confirm the reservation',
  },
  cancel: {
    label: 'Cancel reservation',
    color: 'red',
    variant: 'outline',
    run: cancelReservation,
    done: 'Reservation cancelled. The table is free again.',
    failed: 'Could not cancel the reservation',
    confirm: {
      title: 'Cancel this reservation?',
      body: (r) =>
        `${r.customerName}'s booking of table #${r.tableNumber} on ${formatDate(datePart(r.startsAt))} at ${formatTime(r.startsAt)} will be cancelled and the table freed. This cannot be undone.`,
      button: 'Cancel reservation',
    },
  },
  noShow: {
    label: 'Mark as no-show',
    color: 'red',
    variant: 'light',
    run: markReservationNoShow,
    done: 'Reservation marked as no-show. The table is free again.',
    failed: 'Could not mark the reservation as no-show',
    confirm: {
      title: 'Mark as no-show?',
      body: (r) =>
        `${r.customerName} did not arrive for table #${r.tableNumber} at ${formatTime(r.startsAt)}. The reservation will be closed as a no-show and the table freed. This cannot be undone.`,
      button: 'Mark as no-show',
    },
  },
};

const CONFLICT_MESSAGE =
  'This reservation was changed elsewhere at the same time. It has been reloaded; check it and try again.';

/** The status actions, and Edit, that the reservation's status, start time and order allow right now. */
export function ReservationActions({ reservation }: { reservation: Reservation }) {
  const now = useKyivNow();
  const queryClient = useQueryClient();
  const [asking, setAsking] = useState<ReservationAction | null>(null);

  const mutation = useMutation({
    mutationFn: (action: ReservationAction) => actions[action].run(reservation.id),
    onSuccess: (updated, action) => {
      queryClient.setQueryData(queryKeys.reservation(updated.id), updated);
      notifySuccess(actions[action].done);
    },
    onError: (error, action) => {
      notifyError(error, { title: actions[action].failed, conflictMessage: CONFLICT_MESSAGE });
    },
    onSettled: (_data, error) => {
      setAsking(null);
      void queryClient.invalidateQueries({ queryKey: queryKeys.reservationLists() });
      // After a success the cache already holds the server's answer; after a 404, 409 or 422 the
      // reservation is stale, so reload it to show what the server has now.
      if (error === null || (isApiError(error) && !error.isServerOrNetwork)) {
        void queryClient.invalidateQueries({ queryKey: queryKeys.reservation(reservation.id) });
      }
    },
  });

  const available = availableReservationActions(reservation, now);
  const editable = canEdit(reservation, now);
  if (available.length === 0 && !editable) return null;

  const busy = mutation.isPending;
  const start = (action: ReservationAction) => {
    if (busy) return;
    if (actions[action].confirm) setAsking(action);
    else mutation.mutate(action);
  };
  const asked = asking ? actions[asking] : null;

  return (
    <>
      <Group gap="sm" role="toolbar" aria-label="Reservation actions">
        {available.map((action) => (
          <Button
            key={action}
            color={actions[action].color}
            variant={actions[action].variant}
            disabled={busy && mutation.variables !== action}
            loading={busy && mutation.variables === action}
            onClick={() => start(action)}
          >
            {actions[action].label}
          </Button>
        ))}
        {editable &&
          (busy ? (
            <Button variant="default" disabled>
              Edit
            </Button>
          ) : (
            <Button component={Link} to={`/reservations/${reservation.id}/edit`} variant="default">
              Edit
            </Button>
          ))}
      </Group>

      <Modal
        opened={asked !== null}
        onClose={() => !busy && setAsking(null)}
        title={asked?.confirm?.title}
        closeOnClickOutside={!busy}
        closeOnEscape={!busy}
        withCloseButton={!busy}
        centered
      >
        {asked?.confirm && asking && (
          <>
            <Text size="sm">{asked.confirm.body(reservation)}</Text>
            <Group justify="flex-end" mt="lg">
              <Button variant="default" onClick={() => setAsking(null)} disabled={busy}>
                Keep reservation
              </Button>
              <Button color="red" loading={busy} onClick={() => !busy && mutation.mutate(asking)}>
                {asked.confirm.button}
              </Button>
            </Group>
          </>
        )}
      </Modal>
    </>
  );
}
