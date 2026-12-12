import { Table, Text } from '@mantine/core';
import type { Customer } from '../../api/customers';
import type { Restaurant } from '../../api/restaurants';
import { formatDate, formatDuration } from '../../lib/time';
import type { TableSelection } from './AvailableTableSearch';

/** Everything that will be booked, shown before the admin confirms. */
export function BookingSummary({
  restaurant,
  selection,
  customer,
  guests,
}: {
  restaurant: Restaurant;
  selection: TableSelection;
  customer: Customer;
  guests: number;
}) {
  const rows: [string, string][] = [
    ['Restaurant', `${restaurant.name} · ${restaurant.address}`],
    ['Table', `Table ${selection.table.number} (${selection.table.seats} seats)`],
    ['Date', formatDate(selection.date)],
    ['Time', selection.timeLabel],
    ['Duration', formatDuration(selection.search.durationMinutes)],
    ['Guests', String(guests)],
    ['Customer', `${customer.name}, ${customer.phone}`],
  ];
  return (
    <Table withTableBorder variant="vertical" aria-label="Booking summary" maw={520} layout="fixed">
      <Table.Tbody>
        {rows.map(([label, value]) => (
          <Table.Tr key={label}>
            <Table.Th w={130}>{label}</Table.Th>
            <Table.Td>
              <Text size="sm" data-testid={`summary-${label.toLowerCase()}`}>
                {value}
              </Text>
            </Table.Td>
          </Table.Tr>
        ))}
      </Table.Tbody>
    </Table>
  );
}
