import { Badge, type MantineSize } from '@mantine/core';
import type { ReservationStatus } from '../../api/reservations';

const statusStyle: Record<ReservationStatus, { color: string; label: string; variant: 'light' | 'filled' | 'outline' }> = {
  Created: { color: 'yellow', label: 'Created', variant: 'light' },
  Confirmed: { color: 'blue', label: 'Confirmed', variant: 'filled' },
  Completed: { color: 'green', label: 'Completed', variant: 'filled' },
  Cancelled: { color: 'gray', label: 'Cancelled', variant: 'outline' },
  NoShow: { color: 'red', label: 'No-show', variant: 'light' },
};

export function statusLabel(status: ReservationStatus) {
  return statusStyle[status].label;
}

/** Colour-coded reservation status. */
export function StatusBadge({ status, size }: { status: ReservationStatus; size?: MantineSize }) {
  const style = statusStyle[status];
  return (
    <Badge color={style.color} variant={style.variant} size={size} data-status={status}>
      {style.label}
    </Badge>
  );
}
