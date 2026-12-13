import { useState } from 'react';
import { ActionIcon, Group, NumberInput, Table, Text, VisuallyHidden } from '@mantine/core';
import type { Order, OrderItem } from '../../api/orders';
import { formatUah } from '../../lib/money';
import { MAX_QUANTITY, MIN_QUANTITY, parseQuantity, quantityStepAllowed } from '../../lib/orderRules';
import type { OrderChange } from './useOrderChanges';

type Props = {
  order: Order;
  /** False for a closed order: the lines are shown read-only. */
  editable: boolean;
  /** A change is in flight (or the order is reloading): every control is disabled. */
  busy: boolean;
  onChange: (change: OrderChange) => void;
};

/** The order's lines: dish, quantity, the unit price locked when the dish was added, and the line total. */
export function OrderLines({ order, editable, busy, onChange }: Props) {
  if (order.items.length === 0) {
    return (
      <Text size="sm" c="dimmed" data-testid="no-order-lines">
        {editable ? 'No dishes yet. Add one from the menu below.' : 'This order has no dishes.'}
      </Text>
    );
  }

  return (
    <div>
      <Table.ScrollContainer minWidth={560}>
        <Table aria-label="Order lines" verticalSpacing="xs" highlightOnHover>
          <Table.Thead>
            <Table.Tr>
              <Table.Th>Dish</Table.Th>
              <Table.Th>Quantity</Table.Th>
              <Table.Th ta="right">Unit price</Table.Th>
              <Table.Th ta="right">Line total</Table.Th>
              {editable && (
                <Table.Th>
                  <VisuallyHidden>Actions</VisuallyHidden>
                </Table.Th>
              )}
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {order.items.map((line) => (
              <Table.Tr key={line.id} data-testid={`order-line-${line.menuItemId}`}>
                <Table.Td>{line.menuItemName}</Table.Td>
                <Table.Td>
                  {editable ? (
                    // Re-mounted whenever the server's quantity changes, so the typed draft starts from it.
                    <QuantityControl key={line.quantity} line={line} busy={busy} onChange={onChange} />
                  ) : (
                    line.quantity
                  )}
                </Table.Td>
                <Table.Td ta="right" data-testid="unit-price">
                  {formatUah(line.unitPrice)}
                </Table.Td>
                <Table.Td ta="right" data-testid="line-total">
                  {formatUah(line.lineTotal)}
                </Table.Td>
                {editable && (
                  <Table.Td ta="right">
                    <ActionIcon
                      variant="subtle"
                      color="red"
                      aria-label={`Remove ${line.menuItemName}`}
                      disabled={busy}
                      onClick={() => onChange({ kind: 'remove', itemId: line.id })}
                    >
                      <span aria-hidden>✕</span>
                    </ActionIcon>
                  </Table.Td>
                )}
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      </Table.ScrollContainer>
      <Text size="xs" c="dimmed" mt={4} data-testid="locked-prices-note">
        Unit prices are locked when a dish is added. Later menu price changes don't affect this order.
      </Text>
    </div>
  );
}

const QUANTITY_HINT = `Enter a whole number from ${MIN_QUANTITY} to ${MAX_QUANTITY}.`;

/** − / typed value / +, kept within 1–1000. A typed value is sent on Enter or when the field loses focus. */
function QuantityControl({
  line,
  busy,
  onChange,
}: {
  line: OrderItem;
  busy: boolean;
  onChange: (change: OrderChange) => void;
}) {
  const [draft, setDraft] = useState<string | number>(line.quantity);
  const [error, setError] = useState<string | undefined>();

  const setQuantity = (quantity: number) => {
    if (quantity !== line.quantity) onChange({ kind: 'quantity', itemId: line.id, quantity });
  };

  /** Sends the typed value; an invalid one is reported (Enter) or dropped in favour of the current quantity (blur). */
  const commit = (via: 'enter' | 'blur') => {
    if (busy) return;
    const quantity = parseQuantity(draft);
    if (quantity === null) {
      if (via === 'enter') {
        setError(QUANTITY_HINT);
      } else {
        setDraft(line.quantity);
        setError(undefined);
      }
      return;
    }
    setError(undefined);
    setQuantity(quantity);
  };

  const step = (by: -1 | 1) => {
    if (quantityStepAllowed(line.quantity, by)) setQuantity(line.quantity + by);
  };

  return (
    <Group gap={4} wrap="nowrap" align="flex-start">
      <ActionIcon
        variant="default"
        size="lg"
        aria-label={`Decrease ${line.menuItemName}`}
        disabled={busy || !quantityStepAllowed(line.quantity, -1)}
        onClick={() => step(-1)}
      >
        <span aria-hidden>−</span>
      </ActionIcon>
      <NumberInput
        aria-label={`Quantity of ${line.menuItemName}`}
        value={draft}
        onChange={(value) => {
          setDraft(value);
          setError(undefined);
        }}
        onKeyDown={(e) => {
          if (e.key === 'Enter') commit('enter');
          if (e.key === 'Escape') {
            setDraft(line.quantity);
            setError(undefined);
          }
        }}
        onBlur={() => commit('blur')}
        allowDecimal={false}
        allowNegative={false}
        clampBehavior="none"
        hideControls
        w={72}
        disabled={busy}
        error={error}
      />
      <ActionIcon
        variant="default"
        size="lg"
        aria-label={`Increase ${line.menuItemName}`}
        disabled={busy || !quantityStepAllowed(line.quantity, 1)}
        onClick={() => step(1)}
      >
        <span aria-hidden>+</span>
      </ActionIcon>
    </Group>
  );
}
