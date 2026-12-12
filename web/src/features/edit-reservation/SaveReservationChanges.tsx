import { useState } from 'react';
import { Button, Card, Group, NumberInput, Stack, Table, Text, Title } from '@mantine/core';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router';
import { updateReservation, type Reservation, type ReservationChanges } from '../../api/reservations';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import { notifyError, notifySuccess } from '../../components/notifyError';
import { compareLocalDateTimes, datePart, formatDate, formatDuration, formatTime } from '../../lib/time';
import type { TableSelection } from '../new-reservation/AvailableTableSearch';

/** Request fields that have an input on this step; 400 errors for any other field go into the notification. */
const INLINE_FIELDS = ['guestCount'] as const;

const isWhole = (value: number | string, min: number, max: number): value is number =>
  typeof value === 'number' && Number.isInteger(value) && value >= min && value <= max;

type Props = {
  reservation: Reservation;
  /** The table chosen in step one, with the search it came from. */
  selection: TableSelection;
  /** Called after a 409: the table was taken meanwhile, so the choice is dropped and availability refreshed. */
  onTableTaken: () => void;
};

/** Step two of editing: the guest count for the chosen table, what changes, and Save. Success opens the card. */
export function SaveReservationChanges({ reservation: r, selection, onTableTaken }: Props) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const seats = selection.table.seats;
  const [guests, setGuests] = useState<number | string>(Math.min(selection.search.guests, seats));

  const save = useMutation({
    mutationFn: (body: ReservationChanges) => updateReservation(r.id, body),
    onSuccess: (updated) => {
      queryClient.setQueryData(queryKeys.reservation(updated.id), updated);
      notifySuccess(`Reservation updated: table ${updated.tableNumber}, ${formatDate(datePart(updated.startsAt))} at ${formatTime(updated.startsAt)}.`);
      void navigate(`/reservations/${updated.id}`);
    },
    onError: (error) => {
      const title = 'Could not save the changes';
      // The reservation may have changed meanwhile (confirmed, cancelled, started): show what the server has now.
      if (isApiError(error) && !error.isServerOrNetwork && !error.isValidation) {
        void queryClient.invalidateQueries({ queryKey: queryKeys.reservation(r.id) });
      }
      if (isApiError(error) && error.isConflict) {
        notifyError(error, {
          title,
          conflictMessage: `Table ${selection.table.number} was just taken by another booking. Free tables have been refreshed; pick another one.`,
        });
        onTableTaken();
        return;
      }
      if (isApiError(error) && error.isValidation) {
        const other = Object.entries(error.fieldErrors)
          .filter(([field]) => !(INLINE_FIELDS as readonly string[]).includes(field))
          .flatMap(([, messages]) => messages);
        if (other.length > 0) notifyError(error, { title, message: other.join(' ') });
        else if (Object.keys(error.fieldErrors).length === 0) notifyError(error, { title });
        return;
      }
      notifyError(error, { title });
    },
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.reservationLists() });
    },
  });

  const fieldErrors = isApiError(save.error) && save.error.isValidation ? save.error.fieldErrors : {};
  const guestsError = fieldErrors.guestCount?.join(' ') || undefined;
  const guestsValid = isWhole(guests, 1, seats);
  const busy = save.isPending;

  const unchanged =
    guestsValid &&
    selection.table.id === r.tableId &&
    compareLocalDateTimes(selection.search.startsAt, r.startsAt) === 0 &&
    selection.search.durationMinutes === r.durationMinutes &&
    guests === r.guestCount;

  const submit = () => {
    if (busy || !guestsValid || unchanged) return;
    save.mutate({
      tableId: selection.table.id,
      startsAt: selection.search.startsAt,
      durationMinutes: selection.search.durationMinutes,
      guestCount: guests,
    });
  };

  return (
    <Card withBorder padding="lg">
      <Stack gap="sm">
        <Title order={3} size="h4">
          2. Guests and save
        </Title>
        <NumberInput
          label="Guests"
          description={`Table ${selection.table.number} seats up to ${seats}`}
          value={guests}
          onChange={(value) => {
            setGuests(value);
            if (save.isError) save.reset();
          }}
          min={1}
          max={seats}
          clampBehavior="strict"
          allowDecimal={false}
          allowNegative={false}
          disabled={busy}
          error={guestsError ?? (guestsValid || guests === '' ? undefined : `Enter 1–${seats} guests.`)}
          w={200}
        />
        {guestsValid && <ChangesSummary reservation={r} selection={selection} guests={guests} />}
        {unchanged && (
          <Text size="sm" c="dimmed" data-testid="no-changes">
            Nothing has changed yet.
          </Text>
        )}
        <Group>
          <Button onClick={submit} loading={busy} disabled={!guestsValid || unchanged}>
            Save changes
          </Button>
        </Group>
      </Stack>
    </Card>
  );
}

/** Each field before and after the edit, with the changed values marked. Dates are calendar dates, as on the card. */
function ChangesSummary({ reservation: r, selection, guests }: { reservation: Reservation; selection: TableSelection; guests: number }) {
  const startsAt = selection.search.startsAt;
  const rows: [string, string, string][] = [
    ['Table', `Table ${r.tableNumber}`, `Table ${selection.table.number} (${selection.table.seats} seats)`],
    ['Date', formatDate(datePart(r.startsAt)), formatDate(datePart(startsAt))],
    ['Time', formatTime(r.startsAt), formatTime(startsAt)],
    ['Duration', formatDuration(r.durationMinutes), formatDuration(selection.search.durationMinutes)],
    ['Guests', String(r.guestCount), String(guests)],
  ];
  const changed: Record<string, boolean> = {
    Table: selection.table.id !== r.tableId,
    Date: datePart(startsAt) !== datePart(r.startsAt),
    Time: formatTime(startsAt) !== formatTime(r.startsAt),
    Duration: selection.search.durationMinutes !== r.durationMinutes,
    Guests: guests !== r.guestCount,
  };
  return (
    <Table withTableBorder aria-label="Changes" maw={560} layout="fixed">
      <Table.Thead>
        <Table.Tr>
          <Table.Th w={110} />
          <Table.Th>Now</Table.Th>
          <Table.Th>After saving</Table.Th>
        </Table.Tr>
      </Table.Thead>
      <Table.Tbody>
        {rows.map(([label, before, after]) => (
          <Table.Tr key={label} data-changed={changed[label] || undefined}>
            <Table.Th>{label}</Table.Th>
            <Table.Td>
              <Text size="sm" c={changed[label] ? 'dimmed' : undefined}>
                {before}
              </Text>
            </Table.Td>
            <Table.Td>
              <Text size="sm" fw={changed[label] ? 700 : undefined} data-testid={`after-${label.toLowerCase()}`}>
                {after}
              </Text>
            </Table.Td>
          </Table.Tr>
        ))}
      </Table.Tbody>
    </Table>
  );
}
