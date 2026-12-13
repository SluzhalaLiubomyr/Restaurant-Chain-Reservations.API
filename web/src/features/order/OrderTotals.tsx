import type { ReactNode } from 'react';
import { Divider, Group, Stack, Text } from '@mantine/core';
import type { Order } from '../../api/orders';
import { formatUah } from '../../lib/money';
import { formatPercent } from './formatPercent';

/** Subtotal, discount and total exactly as the server calculated them. Nothing is computed here. */
export function OrderTotals({ order }: { order: Order }) {
  const hasDiscount = order.discountPercent > 0;
  return (
    <Stack gap={4} maw={360} ml="auto" w="100%" aria-label="Order totals" role="group">
      <TotalRow label="Subtotal" testId="subtotal">
        {formatUah(order.subtotal)}
      </TotalRow>
      <TotalRow label={`Discount (${formatPercent(order.discountPercent)})`} testId="discount">
        {hasDiscount ? `− ${formatUah(order.discountAmount)}` : formatUah(order.discountAmount)}
      </TotalRow>
      <Divider />
      <TotalRow label="Total" testId="total" strong>
        {formatUah(order.total)}
      </TotalRow>
    </Stack>
  );
}

function TotalRow({ label, testId, strong, children }: { label: string; testId: string; strong?: boolean; children: ReactNode }) {
  return (
    <Group justify="space-between" wrap="nowrap">
      <Text size={strong ? 'md' : 'sm'} fw={strong ? 700 : 400} c={strong ? undefined : 'dimmed'}>
        {label}
      </Text>
      <Text size={strong ? 'md' : 'sm'} fw={strong ? 700 : 500} data-testid={`order-${testId}`}>
        {children}
      </Text>
    </Group>
  );
}
