import { Anchor, Center, Group, Loader, NativeSelect, Pagination, SegmentedControl, Stack, Table, Text } from '@mantine/core';
import { useQuery } from '@tanstack/react-query';
import { Link, useNavigate } from 'react-router';
import {
  listDayReservations,
  RESERVATION_STATUSES,
  type DayReservationsFilter,
  type ReservationStatus,
} from '../../api/reservations';
import { queryKeys } from '../../api/queryKeys';
import { ErrorState } from '../../components/ErrorState';
import { formatDuration, formatTime } from '../../lib/time';
import { StatusBadge, statusLabel } from '../reservations/StatusBadge';
import { PAGE_SIZE_OPTIONS } from './dayViewParams';

const ALL = 'all';

type Props = {
  filter: DayReservationsFilter;
  onStatusChange: (status: ReservationStatus | undefined) => void;
  onPageChange: (page: number) => void;
  onPageSizeChange: (pageSize: number) => void;
};

/** The day's reservations as a table, in the server's order (by start time), with a status filter and paging. */
export function DayReservationList({ filter, onStatusChange, onPageChange, onPageSizeChange }: Props) {
  return (
    <Stack gap="sm">
      <SegmentedControl
        aria-label="Status filter"
        value={filter.status ?? ALL}
        onChange={(value) => onStatusChange(value === ALL ? undefined : (value as ReservationStatus))}
        data={[{ value: ALL, label: 'All' }, ...RESERVATION_STATUSES.map((s) => ({ value: s, label: statusLabel(s) }))]}
        style={{ alignSelf: 'flex-start', maxWidth: '100%' }}
      />
      <ReservationPage filter={filter} onPageChange={onPageChange} onPageSizeChange={onPageSizeChange} />
    </Stack>
  );
}

function ReservationPage({ filter, onPageChange, onPageSizeChange }: Omit<Props, 'onStatusChange'>) {
  const navigate = useNavigate();
  const reservations = useQuery({
    queryKey: queryKeys.dayReservations(filter),
    queryFn: ({ signal }) => listDayReservations(filter, signal),
  });

  if (reservations.isPending) {
    return (
      <Center py="xl">
        <Loader aria-label="Loading reservations" />
      </Center>
    );
  }

  if (reservations.isError) {
    return (
      <ErrorState
        title="Could not load reservations"
        error={reservations.error}
        onRetry={() => void reservations.refetch()}
      />
    );
  }

  const { items, totalCount } = reservations.data;

  if (totalCount === 0) {
    return (
      <Text c="dimmed" py="lg" ta="center">
        {filter.status
          ? `No ${statusLabel(filter.status)} reservations on this day.`
          : 'No reservations on this day.'}
      </Text>
    );
  }

  const totalPages = Math.max(1, Math.ceil(totalCount / filter.pageSize));
  const first = (filter.page - 1) * filter.pageSize + 1;
  const last = first + items.length - 1;
  const noun = filter.status ? `${statusLabel(filter.status)} reservation` : 'reservation';

  return (
    <>
      <Text size="sm" c="dimmed" data-testid="reservation-count">
        {totalCount === 1 ? `1 ${noun}` : `${totalCount} ${noun}s`}
        {items.length > 0 && totalPages > 1 && ` · showing ${first}–${last}`}
      </Text>

      {items.length === 0 ? (
        <Text c="dimmed" py="lg" ta="center">
          Page {filter.page} is empty. There {totalPages === 1 ? 'is 1 page' : `are ${totalPages} pages`}.
        </Text>
      ) : (
        <Table.ScrollContainer minWidth={640}>
          <Table striped highlightOnHover verticalSpacing="sm" aria-label="Reservations">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Time</Table.Th>
                <Table.Th>Table</Table.Th>
                <Table.Th>Customer</Table.Th>
                <Table.Th>Guests</Table.Th>
                <Table.Th>Duration</Table.Th>
                <Table.Th>Status</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {items.map((r) => (
                <Table.Tr
                  key={r.id}
                  onClick={() => void navigate(`/reservations/${r.id}`)}
                  style={{ cursor: 'pointer' }}
                  data-testid={`reservation-row-${r.id}`}
                >
                  <Table.Td style={{ whiteSpace: 'nowrap' }}>
                    {formatTime(r.startsAt)}–{formatTime(r.endsAt)}
                  </Table.Td>
                  <Table.Td>#{r.tableNumber}</Table.Td>
                  <Table.Td>
                    {/* The row is clickable; the link makes the card reachable by keyboard and opens in a new tab. */}
                    <Anchor component={Link} to={`/reservations/${r.id}`} c="inherit" onClick={(e) => e.stopPropagation()}>
                      {r.customerName}
                    </Anchor>
                  </Table.Td>
                  <Table.Td>{r.guestCount}</Table.Td>
                  <Table.Td>{formatDuration(r.durationMinutes)}</Table.Td>
                  <Table.Td>
                    <StatusBadge status={r.status} />
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}

      <Group justify="space-between" wrap="wrap" gap="sm">
        <Pagination
          total={totalPages}
          value={Math.min(filter.page, totalPages)}
          onChange={onPageChange}
          getControlProps={(control) => ({ 'aria-label': `${control[0]!.toUpperCase()}${control.slice(1)} page` })}
          getItemProps={(page) => ({ 'aria-label': `Page ${page}` })}
        />
        <NativeSelect
          label="Rows per page"
          value={String(filter.pageSize)}
          onChange={(e) => onPageSizeChange(Number(e.currentTarget.value))}
          data={pageSizeChoices(filter.pageSize)}
          w={130}
          size="xs"
        />
      </Group>
    </>
  );
}

/** The preset sizes, plus the current one if a link set some other valid size. */
function pageSizeChoices(current: number): string[] {
  const sizes: number[] = [...PAGE_SIZE_OPTIONS];
  if (!sizes.includes(current)) sizes.push(current);
  return sizes.sort((a, b) => a - b).map(String);
}
