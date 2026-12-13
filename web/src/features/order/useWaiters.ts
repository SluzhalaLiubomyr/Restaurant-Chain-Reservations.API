import { useQuery } from '@tanstack/react-query';
import { listWaiters } from '../../api/employees';
import { queryKeys } from '../../api/queryKeys';

/** The waiters of one restaurant: the only employees who can serve its orders. */
export function useWaiters(restaurantId: number) {
  return useQuery({
    queryKey: queryKeys.waiters(restaurantId),
    queryFn: ({ signal }) => listWaiters(restaurantId, signal),
  });
}
