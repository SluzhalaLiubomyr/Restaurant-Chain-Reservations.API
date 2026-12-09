import createClient from 'openapi-fetch';
import type { paths } from './schema';
import { apiErrorFromResponse, networkError } from './errors';

/**
 * All calls go to the same origin under /api. The Vite dev server (development) and nginx
 * (docker-compose) proxy that prefix to the API and strip it.
 */
export const API_BASE_PATH = '/api';

export const apiClient = createClient<paths>({
  baseUrl: `${globalThis.location?.origin ?? ''}${API_BASE_PATH}`,
  // Resolve fetch at call time, so test interceptors (MSW) installed after import still apply.
  fetch: (request) => globalThis.fetch(request),
});

type FetchResult<T> = { data?: T; error?: unknown; response: Response };

/**
 * Awaits an openapi-fetch call and returns its data, or throws an ApiError
 * built from the ProblemDetails body (or a network ApiError when the server is unreachable).
 */
export async function unwrap<T>(call: Promise<FetchResult<T>>): Promise<T> {
  let result: FetchResult<T>;
  try {
    result = await call;
  } catch (cause) {
    throw networkError(cause);
  }
  if (!result.response.ok) throw apiErrorFromResponse(result.response, result.error);
  return result.data as T;
}
