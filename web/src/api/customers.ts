import { apiClient, unwrap } from './client';
import type { components } from './schema';

export type Customer = components['schemas']['CustomerResponse'];
export type CustomerPage = components['schemas']['CustomerResponsePagedResponse'];

export const CUSTOMER_SEARCH_PAGE_SIZE = 10;

/** The first page of customers whose name contains `search` (case-insensitive) or whose phone starts with it. */
export function searchCustomers(search: string, signal?: AbortSignal): Promise<CustomerPage> {
  return unwrap(
    apiClient.GET('/customers', {
      params: { query: { Search: search, Page: 1, PageSize: CUSTOMER_SEARCH_PAGE_SIZE } },
      signal,
    }),
  );
}
