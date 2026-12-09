import { RESERVATION_STATUSES, type ReservationStatus } from '../../api/reservations';
import { isIsoDate } from '../../lib/time';

export const DEFAULT_PAGE_SIZE = 20;
export const MAX_PAGE_SIZE = 100;
export const PAGE_SIZE_OPTIONS = [10, 20, 50, 100] as const;

/** The day view's state as read from the URL. Missing or malformed values fall back to defaults. */
export type DayViewParams = {
  date: string;
  status: ReservationStatus | undefined;
  page: number;
  pageSize: number;
};

function isStatus(value: string | null): value is ReservationStatus {
  return value !== null && (RESERVATION_STATUSES as readonly string[]).includes(value);
}

/** A whole number written plainly ("3", not "03", "3.0" or "+3") within [min, max]. */
function parseIntIn(value: string | null, min: number, max: number): number | undefined {
  if (value === null || !/^[1-9]\d{0,5}$/.test(value)) return undefined;
  const n = Number(value);
  return n >= min && n <= max ? n : undefined;
}

export function readDayViewParams(search: URLSearchParams, today: string): DayViewParams {
  const date = search.get('date');
  const status = search.get('status');
  return {
    date: isIsoDate(date) ? date : today,
    status: isStatus(status) ? status : undefined,
    page: parseIntIn(search.get('page'), 1, Number.MAX_SAFE_INTEGER) ?? 1,
    pageSize: parseIntIn(search.get('pageSize'), 1, MAX_PAGE_SIZE) ?? DEFAULT_PAGE_SIZE,
  };
}

/** Names of the present parameters whose value is malformed and is being ignored. */
export function invalidDayViewParams(search: URLSearchParams): string[] {
  const invalid: string[] = [];
  const date = search.get('date');
  if (date !== null && !isIsoDate(date)) invalid.push('date');
  const status = search.get('status');
  if (status !== null && !isStatus(status)) invalid.push('status');
  const page = search.get('page');
  if (page !== null && parseIntIn(page, 1, Number.MAX_SAFE_INTEGER) === undefined) invalid.push('page');
  const pageSize = search.get('pageSize');
  if (pageSize !== null && parseIntIn(pageSize, 1, MAX_PAGE_SIZE) === undefined) invalid.push('pageSize');
  return invalid;
}

/**
 * A copy of `search` with `changes` applied. Defaults (page 1, the default page size, all statuses)
 * are left out of the URL. Changing the day, the status or the page size starts again on page 1.
 */
export type DayViewChanges = Partial<{ date: string; status: ReservationStatus | null; page: number; pageSize: number }>;

export function withDayViewChanges(search: URLSearchParams, changes: DayViewChanges): URLSearchParams {
  const next = new URLSearchParams(search);
  if (changes.date !== undefined) next.set('date', changes.date);
  if (changes.status !== undefined) {
    if (changes.status === null) next.delete('status');
    else next.set('status', changes.status);
  }
  if (changes.pageSize !== undefined) {
    if (changes.pageSize === DEFAULT_PAGE_SIZE) next.delete('pageSize');
    else next.set('pageSize', String(changes.pageSize));
  }
  const resetsPage = changes.date !== undefined || changes.status !== undefined || changes.pageSize !== undefined;
  const page = changes.page ?? (resetsPage ? 1 : undefined);
  if (page !== undefined) {
    if (page <= 1) next.delete('page');
    else next.set('page', String(page));
  }
  return next;
}
