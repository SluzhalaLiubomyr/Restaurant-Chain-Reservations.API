import { Anchor, Card, Center, Loader, Stack, Text, Title } from '@mantine/core';
import { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams, useSearchParams } from 'react-router';
import { getRestaurant } from '../../api/restaurants';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import { ErrorState } from '../../components/ErrorState';
import { formatOpeningHours, isIsoDate, todayInKyiv } from '../../lib/time';
import type { Customer } from '../../api/customers';
import { AvailableTableSearch, type TableSelection } from './AvailableTableSearch';
import { BookReservation } from './BookReservation';

/** New reservation for a restaurant, pre-filled with the day from `?date=` (the day view's day). */
export function NewReservationPage() {
  const { restaurantId: param } = useParams();
  const restaurantId = Number(param);
  if (!Number.isInteger(restaurantId) || restaurantId <= 0) return <RestaurantNotFound />;
  return <NewReservation restaurantId={restaurantId} />;
}

function NewReservation({ restaurantId }: { restaurantId: number }) {
  const [searchParams] = useSearchParams();
  const dateParam = searchParams.get('date');
  const date = isIsoDate(dateParam) ? dateParam : todayInKyiv();
  const queryClient = useQueryClient();
  const [selection, setSelection] = useState<TableSelection | null>(null);
  // Kept when the table or search changes, so a refreshed search doesn't lose the customer.
  const [customer, setCustomer] = useState<Customer | null>(null);

  const tableTaken = () => {
    if (!selection) return;
    setSelection(null);
    void queryClient.refetchQueries({ queryKey: queryKeys.availableTables(selection.search) });
  };

  const restaurant = useQuery({
    queryKey: queryKeys.restaurant(restaurantId),
    queryFn: ({ signal }) => getRestaurant(restaurantId, signal),
  });

  if (restaurant.isError && isApiError(restaurant.error) && restaurant.error.isNotFound) {
    return <RestaurantNotFound />;
  }

  return (
    <Stack>
      <Anchor component={Link} to={`/restaurants/${restaurantId}/day?date=${date}`} size="sm">
        ← Back to the day view
      </Anchor>
      <Title order={2}>New reservation</Title>

      {restaurant.isPending && (
        <Center py="md">
          <Loader size="sm" aria-label="Loading restaurant" />
        </Center>
      )}
      {restaurant.isError && (
        <ErrorState
          title="Could not load the restaurant"
          error={restaurant.error}
          onRetry={() => void restaurant.refetch()}
        />
      )}
      {restaurant.isSuccess && (
        <>
          <Stack gap={2}>
            <Text fw={600}>{restaurant.data.name}</Text>
            <Text c="dimmed" size="sm">
              {restaurant.data.address}
            </Text>
            <Text size="sm" data-testid="opening-hours">
              Open {formatOpeningHours(restaurant.data)}
            </Text>
          </Stack>
          <Card withBorder padding="lg">
            <Stack gap="sm">
              <Title order={3} size="h4">
                1. Find a free table
              </Title>
              <AvailableTableSearch
                restaurant={restaurant.data}
                initialDate={date}
                selectedTableId={selection?.table.id ?? null}
                onSelect={setSelection}
              />
            </Stack>
          </Card>
          {selection && (
            <BookReservation
              // A new table or slot starts the guest count afresh from the search.
              key={`${selection.table.id}|${selection.search.startsAt}|${selection.search.durationMinutes}|${selection.search.guests}`}
              restaurant={restaurant.data}
              selection={selection}
              customer={customer}
              onCustomerChange={setCustomer}
              onTableTaken={tableTaken}
            />
          )}
        </>
      )}
    </Stack>
  );
}

function RestaurantNotFound() {
  return (
    <Stack align="center" mt="xl">
      <Title order={2}>Restaurant not found</Title>
      <Text c="dimmed">This restaurant does not exist.</Text>
      <Anchor component={Link} to="/">
        Back to restaurants
      </Anchor>
    </Stack>
  );
}
