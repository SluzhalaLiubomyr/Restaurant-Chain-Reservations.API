import { Alert, Button, Group, Loader, NativeSelect, Text } from '@mantine/core';
import { describeError } from '../../api/errors';
import { useWaiters } from './useWaiters';

/**
 * Picks a waiter of one restaurant. Only that restaurant's waiters are listed (no managers, no other
 * branches), so the choice can't break the "waiter of this restaurant" rule.
 */
export function WaiterSelect({
  restaurantId,
  value,
  onChange,
  disabled,
  error,
}: {
  restaurantId: number;
  value: number | null;
  onChange: (waiterId: number | null) => void;
  disabled?: boolean;
  error?: string;
}) {
  const waiters = useWaiters(restaurantId);

  if (waiters.isPending) {
    return (
      <Group gap="xs">
        <Loader size="xs" aria-label="Loading waiters" />
        <Text size="sm" c="dimmed">
          Loading waiters…
        </Text>
      </Group>
    );
  }

  if (waiters.isError) {
    return (
      <Alert color="red" title="Could not load the waiters">
        <Text size="sm">{describeError(waiters.error)}</Text>
        <Button size="xs" variant="light" mt="xs" onClick={() => void waiters.refetch()}>
          Retry
        </Button>
      </Alert>
    );
  }

  if (waiters.data.length === 0) {
    return (
      <Alert color="yellow" title="No waiters" data-testid="no-waiters">
        This restaurant has no waiters yet. A waiter must be added before an order can be opened.
      </Alert>
    );
  }

  return (
    <NativeSelect
      label="Waiter"
      description="Only this restaurant's waiters are listed."
      value={value === null ? '' : String(value)}
      onChange={(e) => onChange(e.currentTarget.value === '' ? null : Number(e.currentTarget.value))}
      disabled={disabled}
      error={error}
      data={[
        { value: '', label: 'Choose a waiter…', disabled: true },
        ...waiters.data.map((w) => ({ value: String(w.id), label: w.name })),
      ]}
    />
  );
}
