import { useState } from 'react';
import { Button, Group, Loader, Select, Stack, Text } from '@mantine/core';
import { useDebouncedValue } from '@mantine/hooks';
import { keepPreviousData, skipToken, useQuery } from '@tanstack/react-query';
import { searchCustomers, type Customer } from '../../api/customers';
import { queryKeys } from '../../api/queryKeys';
import { describeError } from '../../api/errors';

export const CUSTOMER_SEARCH_DEBOUNCE_MS = 300;
export const CUSTOMER_SEARCH_MIN_LENGTH = 2;

type Props = {
  value: Customer | null;
  onChange: (customer: Customer | null) => void;
  /** A server error for the customer field (e.g. a 400 on `customerId`). */
  error?: string;
  disabled?: boolean;
};

/**
 * Search-as-you-type picker for an existing customer: name contains / phone starts with the typed text,
 * debounced, first page of results, each shown with name and phone. Customers can't be created here.
 */
export function CustomerPicker({ value, onChange, error, disabled }: Props) {
  if (value) {
    return (
      <Stack gap={4}>
        <Text size="sm" fw={500}>
          Customer
        </Text>
        <Group gap="sm" data-testid="chosen-customer">
          <Text>{value.name}</Text>
          <Text c="dimmed" size="sm">
            {value.phone}
          </Text>
          <Button size="xs" variant="subtle" onClick={() => onChange(null)} disabled={disabled}>
            Change customer
          </Button>
        </Group>
        {error && (
          <Text size="xs" c="red">
            {error}
          </Text>
        )}
      </Stack>
    );
  }
  return <CustomerSearch onChange={onChange} error={error} disabled={disabled} />;
}

function CustomerSearch({ onChange, error, disabled }: Omit<Props, 'value'>) {
  const [text, setText] = useState('');
  const [debounced] = useDebouncedValue(text.trim(), CUSTOMER_SEARCH_DEBOUNCE_MS);
  const term = debounced.length >= CUSTOMER_SEARCH_MIN_LENGTH ? debounced : null;

  const customers = useQuery({
    queryKey: queryKeys.customerSearch(term ?? ''),
    queryFn: term ? ({ signal }) => searchCustomers(term, signal) : skipToken,
    placeholderData: keepPreviousData,
  });

  const typed = text.trim();
  const tooShort = typed.length < CUSTOMER_SEARCH_MIN_LENGTH;
  const waiting = !tooShort && (typed !== debounced || customers.isFetching);
  const items = !tooShort && term ? (customers.data?.items ?? []) : [];

  const nothingFound = tooShort
    ? `Type at least ${CUSTOMER_SEARCH_MIN_LENGTH} characters of a name or phone.`
    : waiting
      ? 'Searching…'
      : customers.isError
        ? `Could not search customers. ${describeError(customers.error)}`
        : `No customer matches "${typed}". The customer must exist before they can be booked; customers can't be added here.`;

  const byId = new Map(items.map((c) => [String(c.id), c]));

  return (
    <Select
      label="Customer"
      placeholder="Search by name or phone"
      searchable
      searchValue={text}
      onSearchChange={setText}
      value={null}
      onChange={(id) => {
        const customer = id ? byId.get(id) : undefined;
        if (customer) onChange(customer);
      }}
      data={items.map((c) => ({ value: String(c.id), label: c.name }))}
      // The server already filtered; don't filter again by label (a phone search would hide every match).
      filter={({ options }) => options}
      renderOption={({ option }) => {
        const customer = byId.get(option.value);
        return (
          <Group gap="sm" justify="space-between" wrap="nowrap" w="100%">
            <Text size="sm">{option.label}</Text>
            <Text size="xs" c="dimmed">
              {customer?.phone}
            </Text>
          </Group>
        );
      }}
      nothingFoundMessage={nothingFound}
      rightSection={waiting ? <Loader size="xs" aria-label="Searching customers" /> : undefined}
      error={error}
      disabled={disabled}
      maw={420}
    />
  );
}
