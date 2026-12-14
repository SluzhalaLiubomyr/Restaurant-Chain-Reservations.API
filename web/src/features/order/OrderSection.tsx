import type { ReactNode } from 'react';
import { Badge, Card, Center, Divider, Group, Loader, SimpleGrid, Stack, Text, Title } from '@mantine/core';
import { useQuery } from '@tanstack/react-query';
import { getReservationOrder, type Order, type OrderStatus } from '../../api/orders';
import type { Reservation } from '../../api/reservations';
import { queryKeys } from '../../api/queryKeys';
import { ErrorState } from '../../components/ErrorState';
import { datePart, formatDate, formatTime } from '../../lib/time';
import { canEditOrder } from '../../lib/orderRules';
import { formatPercent } from './formatPercent';
import { MenuPicker } from './MenuPicker';
import { OrderLines } from './OrderLines';
import { OrderTotals } from './OrderTotals';
import { useOrderChanges } from './useOrderChanges';
import { OpenOrder } from './OpenOrder';
import { OrderControls } from './OrderControls';
import { useOrderBusy } from './useOrderBusy';
import { useWaiters } from './useWaiters';

/** The order part of the reservation card: the order when there is one, otherwise "Open order". */
export function OrderSection({ reservation }: { reservation: Reservation }) {
  return (
    <Card withBorder padding="lg" component="section" aria-label="Order">
      <Group justify="space-between" wrap="wrap">
        <Title order={3} size="h4">
          Order
        </Title>
        {reservation.orderId !== null ? (
          <Badge color="teal" variant="light" data-testid="order-indicator">
            Order #{reservation.orderId}
          </Badge>
        ) : (
          <Badge color="gray" variant="outline" data-testid="order-indicator">
            No order
          </Badge>
        )}
      </Group>
      {reservation.orderId !== null ? (
        <OrderPanel reservation={reservation} orderId={reservation.orderId} />
      ) : (
        <OpenOrder reservation={reservation} />
      )}
    </Card>
  );
}

function OrderPanel({ reservation, orderId }: { reservation: Reservation; orderId: number }) {
  const order = useQuery({
    queryKey: queryKeys.order(orderId),
    queryFn: ({ signal }) => getReservationOrder(reservation.id, signal),
  });

  if (order.isPending) {
    return (
      <Center py="md">
        <Loader size="sm" aria-label="Loading order" />
      </Center>
    );
  }
  if (order.isError) {
    return (
      <ErrorState title="Could not load the order" error={order.error} onRetry={() => void order.refetch()} />
    );
  }
  return (
    <Stack gap="md">
      <OrderHeader order={order.data} reservationDay={datePart(reservation.startsAt)} />
      <OrderControls order={order.data} reloading={order.isFetching} />
      <Divider />
      <OrderBill order={order.data} reloading={order.isFetching} />
    </Stack>
  );
}

/**
 * The lines, the dish picker (open orders only) and the server's totals. While a change is in flight, or the
 * order is reloading after one failed, every control is disabled so the same change can't be sent twice.
 */
function OrderBill({ order, reloading }: { order: Order; reloading: boolean }) {
  const changes = useOrderChanges(order);
  const editable = canEditOrder(order);
  // Any change to the order (a line, the waiter, closing) disables every control.
  const busy = useOrderBusy(order.id) || reloading;
  const onOrder = new Map(order.items.map((line) => [line.menuItemId, line.quantity]));

  return (
    <Stack gap="md" aria-busy={busy}>
      <Group justify="space-between">
        <Title order={4} size="h5">
          Dishes
        </Title>
        {changes.isPending && <Loader size="xs" aria-label="Saving the order" />}
      </Group>
      <OrderLines order={order} editable={editable} busy={busy} onChange={(change) => changes.mutate(change)} />
      {editable && (
        <MenuPicker
          restaurantId={order.restaurantId}
          onOrder={onOrder}
          disabled={busy}
          onPick={(menuItemId) => changes.mutate({ kind: 'add', menuItemId })}
        />
      )}
      <OrderTotals order={order} />
    </Stack>
  );
}

const orderStatusStyle: Record<OrderStatus, { color: string; label: string }> = {
  Open: { color: 'blue', label: 'Open' },
  Closed: { color: 'green', label: 'Closed' },
};

/** Status, waiter, opened and closed times, and the discount fixed when the order was opened. */
export function OrderHeader({ order, reservationDay }: { order: Order; reservationDay: string }) {
  const waiters = useWaiters(order.restaurantId);
  const waiter = waiters.data?.find((w) => w.id === order.waiterId);
  const hasDiscount = order.discountPercent > 0;

  return (
    <Stack gap="md" mt="md">
      <SimpleGrid cols={{ base: 2, sm: 4 }} spacing="lg" verticalSpacing="md">
        <OrderField label="Status">
          <Badge color={orderStatusStyle[order.status].color} variant="light" data-order-status={order.status}>
            {orderStatusStyle[order.status].label}
          </Badge>
        </OrderField>
        <OrderField label="Waiter">
          {waiter ? waiter.name : waiters.isPending ? 'Loading…' : `Waiter #${order.waiterId}`}
        </OrderField>
        <OrderField label="Opened">{formatMoment(order.createdAt, reservationDay)}</OrderField>
        {order.closedAt !== null && <OrderField label="Closed">{formatMoment(order.closedAt, reservationDay)}</OrderField>}
        <OrderField label="Discount">{hasDiscount ? `${formatPercent(order.discountPercent)}` : 'None'}</OrderField>
      </SimpleGrid>
      {hasDiscount && (
        <Group gap="xs" data-testid="loyalty-discount">
          <Badge color="grape" variant="filled">
            Loyalty discount {formatPercent(order.discountPercent)}
          </Badge>
          <Text size="sm" c="dimmed">
            The customer has 5 or more completed visits with an order here. The discount was fixed when the order was opened.
          </Text>
        </Group>
      )}
    </Stack>
  );
}

/** "19:05", with the date added when it isn't the reservation's day (e.g. an order closed after midnight). */
function formatMoment(value: string, reservationDay: string): string {
  const day = datePart(value);
  return day === reservationDay ? formatTime(value) : `${formatTime(value)}, ${formatDate(day)}`;
}

function OrderField({ label, children }: { label: string; children: ReactNode }) {
  const id = `order-field-${label.toLowerCase()}`;
  return (
    <Stack gap={2} role="group" aria-labelledby={id}>
      <Text id={id} size="xs" c="dimmed" tt="uppercase" fw={600}>
        {label}
      </Text>
      <Text component="div" fw={500} data-testid={id}>
        {children}
      </Text>
    </Stack>
  );
}
