import type { ReactNode } from 'react';
import { Alert, Anchor, Badge, Card, Center, Group, Loader, SimpleGrid, Stack, Text, Title } from '@mantine/core';
import { useQuery } from '@tanstack/react-query';
import { Link, useParams } from 'react-router';
import { getReservation, isFinalStatus, type Reservation } from '../../api/reservations';
import { getRestaurant } from '../../api/restaurants';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import { ErrorState } from '../../components/ErrorState';
import { datePart, formatDate, formatDuration, formatTime } from '../../lib/time';
import { StatusBadge, statusLabel } from '../reservations/StatusBadge';
import { ReservationActions } from './ReservationActions';

/** The reservation card: one reservation in full, with its order status. Keyed by the id in the URL. */
export function ReservationCardPage() {
  const { reservationId: param } = useParams();
  const reservationId = Number(param);
  if (!Number.isInteger(reservationId) || reservationId <= 0) return <ReservationNotFound />;
  return <ReservationCard reservationId={reservationId} />;
}

function ReservationCard({ reservationId }: { reservationId: number }) {
  const reservation = useQuery({
    queryKey: queryKeys.reservation(reservationId),
    queryFn: ({ signal }) => getReservation(reservationId, signal),
  });

  if (reservation.isPending) {
    return (
      <Center py="xl">
        <Loader aria-label="Loading reservation" />
      </Center>
    );
  }

  if (reservation.isError) {
    if (isApiError(reservation.error) && reservation.error.isNotFound) return <ReservationNotFound />;
    return (
      <Stack>
        <BackToRestaurants />
        <ErrorState
          title="Could not load the reservation"
          error={reservation.error}
          onRetry={() => void reservation.refetch()}
        />
      </Stack>
    );
  }

  return <ReservationDetails reservation={reservation.data} />;
}

function ReservationDetails({ reservation: r }: { reservation: Reservation }) {
  const day = datePart(r.startsAt);
  const endsNextDay = datePart(r.endsAt) !== day;

  const restaurant = useQuery({
    queryKey: queryKeys.restaurant(r.restaurantId),
    queryFn: ({ signal }) => getRestaurant(r.restaurantId, signal),
  });

  return (
    <Stack maw={880}>
      <Anchor component={Link} to={`/restaurants/${r.restaurantId}/day?date=${day}`} size="sm">
        ← Back to {formatDate(day)}
      </Anchor>

      <Group justify="space-between" align="flex-start" wrap="wrap">
        <Stack gap={2}>
          <Title order={2}>Reservation #{r.id}</Title>
          <Text c="dimmed" size="sm" data-testid="restaurant-name">
            {restaurant.isSuccess
              ? `${restaurant.data.name} · ${restaurant.data.address}`
              : restaurant.isError
                ? `Restaurant #${r.restaurantId}`
                : 'Loading restaurant…'}
          </Text>
        </Stack>
        <StatusBadge status={r.status} size="lg" />
      </Group>

      <ReservationActions reservation={r} />

      {isFinalStatus(r.status) && (
        <Alert color="gray" title={`${statusLabel(r.status)} · read-only`} data-testid="final-status">
          This reservation is {statusLabel(r.status).toLowerCase()}. Its status is final, so nothing more can be
          done with it.
        </Alert>
      )}

      <Card withBorder padding="lg" component="section" aria-label="Reservation">
        <SimpleGrid cols={{ base: 2, sm: 3 }} spacing="lg" verticalSpacing="md">
          <Field label="Customer">{r.customerName}</Field>
          <Field label="Table">#{r.tableNumber}</Field>
          <Field label="Guests">{r.guestCount}</Field>
          <Field label="Date">{formatDate(day)}</Field>
          <Field label="Time">
            {formatTime(r.startsAt)}–{formatTime(r.endsAt)}
            {endsNextDay && (
              <Text span c="dimmed" size="sm">
                {' '}
                (next day)
              </Text>
            )}
          </Field>
          <Field label="Duration">{formatDuration(r.durationMinutes)}</Field>
        </SimpleGrid>
      </Card>

      <Card withBorder padding="lg" component="section" aria-label="Order">
        <Group justify="space-between" wrap="wrap">
          <Title order={3} size="h4">
            Order
          </Title>
          {r.orderId !== null ? (
            <Badge color="teal" variant="light" data-testid="order-indicator">
              Order #{r.orderId}
            </Badge>
          ) : (
            <Badge color="gray" variant="outline" data-testid="order-indicator">
              No order
            </Badge>
          )}
        </Group>
        <Text size="sm" c="dimmed" mt="xs">
          {r.orderId !== null
            ? 'This reservation has an order.'
            : 'No order has been opened for this reservation yet.'}
        </Text>
      </Card>
    </Stack>
  );
}

function Field({ label, children }: { label: string; children: ReactNode }) {
  const id = `field-${label.toLowerCase()}`;
  return (
    <Stack gap={2} role="group" aria-labelledby={id}>
      <Text id={id} size="xs" c="dimmed" tt="uppercase" fw={600}>
        {label}
      </Text>
      <Text fw={500} data-testid={id}>
        {children}
      </Text>
    </Stack>
  );
}

function BackToRestaurants() {
  return (
    <Anchor component={Link} to="/" size="sm">
      ← All restaurants
    </Anchor>
  );
}

export function ReservationNotFound() {
  return (
    <Stack align="center" mt="xl">
      <Title order={2}>Reservation not found</Title>
      <Text c="dimmed">This reservation does not exist. It may have been deleted.</Text>
      <Anchor component={Link} to="/">
        Back to restaurants
      </Anchor>
    </Stack>
  );
}
