import { useState } from 'react';
import { Alert, Anchor, Card, Center, Loader, Stack, Table, Text, Title } from '@mantine/core';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router';
import { getReservation, type Reservation } from '../../api/reservations';
import { getRestaurant, type Restaurant } from '../../api/restaurants';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import { ErrorState } from '../../components/ErrorState';
import { canEdit } from '../../lib/reservationRules';
import { datePart, formatDate, formatDuration, formatOpeningHours, formatTime } from '../../lib/time';
import { useKyivNow } from '../../lib/useKyivNow';
import { AvailableTableSearch, type TableSelection } from '../new-reservation/AvailableTableSearch';
import { ReservationNotFound } from '../reservation-card/ReservationCardPage';
import { SaveReservationChanges } from './SaveReservationChanges';

/** Edit a reservation's table, start, duration and guests, keyed by the id in the URL. */
export function EditReservationPage() {
  const { reservationId: param } = useParams();
  const reservationId = Number(param);
  if (!Number.isInteger(reservationId) || reservationId <= 0) return <ReservationNotFound />;
  return <EditReservation reservationId={reservationId} />;
}

function EditReservation({ reservationId }: { reservationId: number }) {
  const reservation = useQuery({
    queryKey: queryKeys.reservation(reservationId),
    queryFn: ({ signal }) => getReservation(reservationId, signal),
  });
  const restaurantId = reservation.data?.restaurantId;
  const restaurant = useQuery({
    queryKey: queryKeys.restaurant(restaurantId ?? 0),
    queryFn: ({ signal }) => getRestaurant(restaurantId!, signal),
    enabled: restaurantId !== undefined,
  });

  if (reservation.isError) {
    if (isApiError(reservation.error) && reservation.error.isNotFound) return <ReservationNotFound />;
    return (
      <ErrorState
        title="Could not load the reservation"
        error={reservation.error}
        onRetry={() => void reservation.refetch()}
      />
    );
  }
  if (restaurant.isError) {
    return (
      <ErrorState title="Could not load the restaurant" error={restaurant.error} onRetry={() => void restaurant.refetch()} />
    );
  }
  if (reservation.isPending || restaurant.isPending) {
    return (
      <Center py="xl">
        <Loader aria-label="Loading reservation" />
      </Center>
    );
  }

  return <EditForm reservation={reservation.data} restaurant={restaurant.data} />;
}

function EditForm({ reservation: r, restaurant }: { reservation: Reservation; restaurant: Restaurant }) {
  const now = useKyivNow();
  const queryClient = useQueryClient();
  const [selection, setSelection] = useState<TableSelection | null>(null);
  const cardUrl = `/reservations/${r.id}`;

  const tableTaken = () => {
    if (!selection) return;
    setSelection(null);
    void queryClient.refetchQueries({ queryKey: queryKeys.availableTables(selection.search) });
  };

  return (
    <Stack maw={880}>
      <Anchor component={Link} to={cardUrl} size="sm">
        ← Back to reservation #{r.id}
      </Anchor>
      <Stack gap={2}>
        <Title order={2}>Edit reservation #{r.id}</Title>
        <Text c="dimmed" size="sm">
          {restaurant.name} · {restaurant.address} · Open {formatOpeningHours(restaurant)}
        </Text>
      </Stack>

      <CurrentBooking reservation={r} />

      {!canEdit(r, now) ? (
        <Alert color="yellow" title="This reservation can no longer be edited" data-testid="not-editable">
          <Text size="sm">
            Only a Created or Confirmed reservation that has not started and has no order can be edited.
          </Text>
          <Anchor component={Link} to={cardUrl} size="sm">
            Back to the reservation
          </Anchor>
        </Alert>
      ) : (
        <>
          <Card withBorder padding="lg">
            <Stack gap="sm">
              <Title order={3} size="h4">
                1. Find a free table
              </Title>
              <Text size="sm" c="dimmed">
                The form starts from the current booking. This reservation's own slot counts as free, so it can
                keep its table.
              </Text>
              <AvailableTableSearch
                restaurant={restaurant}
                initialDate={datePart(r.startsAt)}
                initial={{ startsAt: r.startsAt, durationMinutes: r.durationMinutes, guests: r.guestCount }}
                excludeReservationId={r.id}
                selectedTableId={selection?.table.id ?? null}
                onSelect={setSelection}
              />
            </Stack>
          </Card>
          {selection && (
            <SaveReservationChanges
              // A new table or slot starts the guest count afresh from the search.
              key={`${selection.table.id}|${selection.search.startsAt}|${selection.search.durationMinutes}|${selection.search.guests}`}
              reservation={r}
              selection={selection}
              onTableTaken={tableTaken}
            />
          )}
        </>
      )}
    </Stack>
  );
}

function CurrentBooking({ reservation: r }: { reservation: Reservation }) {
  const rows: [string, string][] = [
    ['Customer', r.customerName],
    ['Table', `Table ${r.tableNumber}`],
    ['Date', formatDate(datePart(r.startsAt))],
    ['Time', `${formatTime(r.startsAt)}–${formatTime(r.endsAt)}`],
    ['Duration', formatDuration(r.durationMinutes)],
    ['Guests', String(r.guestCount)],
  ];
  return (
    <Table withTableBorder variant="vertical" aria-label="Current booking" maw={520} layout="fixed">
      <Table.Tbody>
        {rows.map(([label, value]) => (
          <Table.Tr key={label}>
            <Table.Th w={130}>{label}</Table.Th>
            <Table.Td>
              <Text size="sm" data-testid={`current-${label.toLowerCase()}`}>
                {value}
              </Text>
            </Table.Td>
          </Table.Tr>
        ))}
      </Table.Tbody>
    </Table>
  );
}
