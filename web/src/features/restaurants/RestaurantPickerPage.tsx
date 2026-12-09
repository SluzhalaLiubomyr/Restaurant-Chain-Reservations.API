import { Card, Center, Loader, SimpleGrid, Stack, Text, Title } from '@mantine/core';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { listRestaurants } from '../../api/restaurants';
import { queryKeys } from '../../api/queryKeys';
import { ErrorState } from '../../components/ErrorState';

export function RestaurantPickerPage() {
  const restaurants = useQuery({
    queryKey: queryKeys.restaurants(),
    queryFn: ({ signal }) => listRestaurants(signal),
  });

  return (
    <Stack>
      <Title order={2}>Choose a restaurant</Title>

      {restaurants.isPending && (
        <Center py="xl">
          <Loader aria-label="Loading restaurants" />
        </Center>
      )}

      {restaurants.isError && (
        <ErrorState
          title="Could not load restaurants"
          error={restaurants.error}
          onRetry={() => void restaurants.refetch()}
        />
      )}

      {restaurants.isSuccess && restaurants.data.length === 0 && (
        <Text c="dimmed">There are no restaurants yet.</Text>
      )}

      {restaurants.isSuccess && restaurants.data.length > 0 && (
        <SimpleGrid cols={{ base: 1, sm: 2, lg: 3 }} component="ul" style={{ listStyle: 'none', padding: 0 }}>
          {restaurants.data.map((r) => (
            <li key={r.id}>
              <Card
                component={Link}
                to={`/restaurants/${r.id}/day`}
                withBorder
                padding="md"
                h="100%"
              >
                <Text fw={600}>{r.name}</Text>
                <Text size="sm" c="dimmed">
                  {r.address}
                </Text>
              </Card>
            </li>
          ))}
        </SimpleGrid>
      )}
    </Stack>
  );
}
