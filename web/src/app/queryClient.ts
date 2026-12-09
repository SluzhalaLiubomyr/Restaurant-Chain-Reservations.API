import { QueryClient } from '@tanstack/react-query';
import { isApiError } from '../api/errors';

export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        refetchOnWindowFocus: true,
        // Retry only failures that may be transient; a 4xx will not change on retry.
        retry: (failureCount, error) =>
          failureCount < 2 && (!isApiError(error) || error.isServerOrNetwork),
      },
    },
  });
}
