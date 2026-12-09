import { useEffect } from 'react';
import { ActionIcon, Anchor, Button, Center, Group, Loader, Stack, Text, Title } from '@mantine/core';
import { DatePickerInput } from '@mantine/dates';
import { useQuery } from '@tanstack/react-query';
import { Link, useParams, useSearchParams } from 'react-router';
import { getRestaurant } from '../../api/restaurants';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import { ErrorState } from '../../components/ErrorState';
import { addDays, formatDate, formatOpeningHours, todayInKyiv } from '../../lib/time';
import { DayReservationList } from './DayReservationList';
import { invalidDayViewParams, readDayViewParams, withDayViewChanges, type DayViewChanges } from './dayViewParams';

/** The day view: one restaurant's reservations for one Kyiv day. Restaurant and date live in the URL. */
export function DayViewPage() {
  const { restaurantId: restaurantIdParam } = useParams();
  const restaurantId = Number(restaurantIdParam);
  const validId = Number.isInteger(restaurantId) && restaurantId > 0;

  if (!validId) return <RestaurantNotFound />;
  return <DayView restaurantId={restaurantId} />;
}

function DayView({ restaurantId }: { restaurantId: number }) {
  const [searchParams, setSearchParams] = useSearchParams();
  const today = todayInKyiv();
  const { date, status, page, pageSize } = readDayViewParams(searchParams, today);
  const invalid = invalidDayViewParams(searchParams).join(',');

  // Malformed values in a hand-edited or old link are dropped, so the URL matches what is shown.
  useEffect(() => {
    if (invalid === '') return;
    setSearchParams(
      (prev) => {
        const next = new URLSearchParams(prev);
        for (const name of invalid.split(',')) next.delete(name);
        return next;
      },
      { replace: true },
    );
  }, [invalid, setSearchParams]);

  const change = (changes: DayViewChanges) => setSearchParams((prev) => withDayViewChanges(prev, changes));
  const goToDate = (nextDate: string) => change({ date: nextDate });

  const restaurant = useQuery({
    queryKey: queryKeys.restaurant(restaurantId),
    queryFn: ({ signal }) => getRestaurant(restaurantId, signal),
  });

  if (restaurant.isError && isApiError(restaurant.error) && restaurant.error.isNotFound) {
    return <RestaurantNotFound />;
  }

  return (
    <Stack>
      <Anchor component={Link} to="/" size="sm">
        ← All restaurants
      </Anchor>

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
        <Stack gap={2}>
          <Title order={2}>{restaurant.data.name}</Title>
          <Text c="dimmed" size="sm">
            {restaurant.data.address}
          </Text>
          <Text size="sm" data-testid="opening-hours">
            Open {formatOpeningHours(restaurant.data)}
          </Text>
        </Stack>
      )}

      <Group gap="xs" wrap="wrap">
        <ActionIcon
          variant="default"
          size="lg"
          aria-label="Previous day"
          onClick={() => goToDate(addDays(date, -1))}
        >
          ‹
        </ActionIcon>
        <DatePickerInput
          aria-label="Day"
          value={date}
          onChange={(value) => value && goToDate(value)}
          valueFormat="ddd D MMM YYYY"
          firstDayOfWeek={1}
          w={180}
        />
        <ActionIcon variant="default" size="lg" aria-label="Next day" onClick={() => goToDate(addDays(date, 1))}>
          ›
        </ActionIcon>
        <Button variant="subtle" onClick={() => goToDate(today)} disabled={date === today}>
          Today
        </Button>
      </Group>

      <Group justify="space-between" wrap="wrap">
        <Title order={3} size="h4">
          {formatDate(date)}
          {date === today && (
            <Text span c="dimmed" fw={400} inherit>
              {' '}
              · today
            </Text>
          )}
        </Title>
        <Button component={Link} to={`/restaurants/${restaurantId}/reservations/new?date=${date}`}>
          New reservation
        </Button>
      </Group>

      <DayReservationList
        filter={{ restaurantId, date, status, page, pageSize }}
        onStatusChange={(next) => change({ status: next ?? null })}
        onPageChange={(next) => change({ page: next })}
        onPageSizeChange={(next) => change({ pageSize: next })}
      />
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
