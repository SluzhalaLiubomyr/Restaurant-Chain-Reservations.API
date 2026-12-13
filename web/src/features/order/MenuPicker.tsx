import { useState } from 'react';
import { Alert, Button, Group, Select, Text, type ComboboxItem, type ComboboxItemGroup } from '@mantine/core';
import { useQuery } from '@tanstack/react-query';
import { listAvailableMenuItems, type MenuItem } from '../../api/menu';
import { queryKeys } from '../../api/queryKeys';
import { describeError } from '../../api/errors';
import { formatUah } from '../../lib/money';

/** Groups the menu by category, keeping the server's order (category, then name). */
export function groupMenuByCategory(items: readonly MenuItem[]): ComboboxItemGroup<ComboboxItem>[] {
  const groups = new Map<string, ComboboxItemGroup<ComboboxItem>>();
  for (const item of items) {
    let group = groups.get(item.category);
    if (!group) {
      group = { group: item.category, items: [] };
      groups.set(item.category, group);
    }
    group.items.push({ value: String(item.id), label: item.name });
  }
  return [...groups.values()];
}

type Props = {
  restaurantId: number;
  /** Portions already on the order, by menu item id: shown so the admin sees picking adds to that line. */
  onOrder: ReadonlyMap<number, number>;
  disabled: boolean;
  onPick: (menuItemId: number) => void;
};

/**
 * Picks a dish to add: the restaurant's available menu items, grouped by category, searchable by name,
 * each with its current price. Picking adds one portion (to the existing line if the dish is already ordered).
 */
export function MenuPicker({ restaurantId, onOrder, disabled, onPick }: Props) {
  const [search, setSearch] = useState('');
  const menu = useQuery({
    queryKey: queryKeys.availableMenu(restaurantId),
    queryFn: ({ signal }) => listAvailableMenuItems(restaurantId, signal),
  });

  if (menu.isError) {
    return (
      <Alert color="red" title="Could not load the menu">
        <Text size="sm">{describeError(menu.error)}</Text>
        <Button size="xs" variant="light" mt="xs" onClick={() => void menu.refetch()}>
          Retry
        </Button>
      </Alert>
    );
  }
  if (menu.isSuccess && menu.data.length === 0) {
    return (
      <Alert color="yellow" title="No dishes" data-testid="empty-menu">
        This restaurant has no available dishes on its menu.
      </Alert>
    );
  }

  const byId = new Map((menu.data ?? []).map((m) => [String(m.id), m]));

  return (
    <Select
      label="Add a dish"
      description="Adds one portion. A dish already on the order is added to its line."
      placeholder={menu.isPending ? 'Loading the menu…' : 'Search the menu'}
      searchable
      searchValue={search}
      onSearchChange={setSearch}
      value={null}
      onChange={(id) => {
        if (!id) return;
        setSearch('');
        onPick(Number(id));
      }}
      data={groupMenuByCategory(menu.data ?? [])}
      renderOption={({ option }) => {
        const item = byId.get(option.value);
        const ordered = item ? onOrder.get(item.id) : undefined;
        return (
          <Group gap="sm" justify="space-between" wrap="nowrap" w="100%">
            <Text size="sm">
              {option.label}
              {ordered !== undefined && (
                <Text span size="xs" c="dimmed">
                  {' '}
                  (×{ordered} on order)
                </Text>
              )}
            </Text>
            <Text size="sm" c="dimmed">
              {item ? formatUah(item.price) : ''}
            </Text>
          </Group>
        );
      }}
      nothingFoundMessage={`No available dish matches "${search.trim()}".`}
      maxDropdownHeight={320}
      disabled={disabled || menu.isPending}
      maw={480}
    />
  );
}
