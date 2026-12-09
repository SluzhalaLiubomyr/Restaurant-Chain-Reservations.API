/**
 * Kyiv-local wall-clock helpers.
 *
 * The API speaks Europe/Kyiv local time without an offset: dates are `YYYY-MM-DD`,
 * date-times are `YYYY-MM-DDTHH:mm:ss`, times of day are `HH:mm:ss`. These values are
 * handled as strings and plain calendar arithmetic, never through the browser's time zone,
 * so the UI shows the restaurant's clock wherever the device is.
 */

export const KYIV_TIME_ZONE = 'Europe/Kyiv';

/** A calendar date, `YYYY-MM-DD`. */
export type IsoDate = string;

const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})$/;
const TIME_OF_DAY = /(?:^|T)(\d{2}):(\d{2})(?::\d{2}(?:\.\d+)?)?/;

function kyivFormatter(options: Intl.DateTimeFormatOptions) {
  try {
    return new Intl.DateTimeFormat('en-CA', { ...options, timeZone: KYIV_TIME_ZONE });
  } catch {
    // ICU data older than 2022 only knows the former name of the zone.
    return new Intl.DateTimeFormat('en-CA', { ...options, timeZone: 'Europe/Kiev' });
  }
}

const kyivDateFormatter = kyivFormatter({ year: 'numeric', month: '2-digit', day: '2-digit' });

/** Today's date in Europe/Kyiv, whatever the browser's time zone. */
export function todayInKyiv(now: Date = new Date()): IsoDate {
  const parts = kyivDateFormatter.formatToParts(now);
  const part = (type: Intl.DateTimeFormatPartTypes) => parts.find((p) => p.type === type)!.value;
  return `${part('year')}-${part('month')}-${part('day')}`;
}

/** True for a real calendar date in `YYYY-MM-DD` form (rejects e.g. 2026-02-30). */
export function isIsoDate(value: string | null | undefined): value is IsoDate {
  if (!value) return false;
  const match = ISO_DATE.exec(value);
  if (!match) return false;
  const [, y, m, d] = match.map(Number) as [number, number, number, number];
  const date = new Date(Date.UTC(y, m - 1, d));
  return date.getUTCFullYear() === y && date.getUTCMonth() === m - 1 && date.getUTCDate() === d;
}

function toUtcDate(date: IsoDate): Date {
  if (!isIsoDate(date)) throw new RangeError(`Not a date: ${date}`);
  const [y, m, d] = date.split('-').map(Number) as [number, number, number];
  return new Date(Date.UTC(y, m - 1, d));
}

function fromUtcDate(date: Date): IsoDate {
  return date.toISOString().slice(0, 10);
}

/** Adds whole calendar days (negative to go back). */
export function addDays(date: IsoDate, days: number): IsoDate {
  const d = toUtcDate(date);
  d.setUTCDate(d.getUTCDate() + days);
  return fromUtcDate(d);
}

const longDateFormatter = new Intl.DateTimeFormat('en-GB', {
  weekday: 'long',
  day: 'numeric',
  month: 'long',
  year: 'numeric',
  timeZone: 'UTC',
});

/** e.g. "Wednesday 9 December 2026". */
export function formatDate(date: IsoDate): string {
  return longDateFormatter.format(toUtcDate(date)).replace(',', '');
}

/**
 * "HH:mm" (24-hour) from a local date-time (`2026-12-09T19:30:00`) or a time of day (`19:30:00`).
 * The string is read as is: no time zone conversion happens.
 */
export function formatTime(value: string): string {
  const match = TIME_OF_DAY.exec(value);
  if (!match) throw new RangeError(`Not a time: ${value}`);
  return `${match[1]}:${match[2]}`;
}

/** The calendar date of a local date-time, `YYYY-MM-DD`. */
export function datePart(localDateTime: string): IsoDate {
  return localDateTime.slice(0, 10);
}

/** e.g. 90 → "1h 30m", 120 → "2h", 45 → "45m". */
export function formatDuration(minutes: number): string {
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  if (h === 0) return `${m}m`;
  return m === 0 ? `${h}h` : `${h}h ${m}m`;
}

/** e.g. "18:00–02:00 (closes after midnight)". */
export function formatOpeningHours(hours: {
  openTime: string;
  closeTime: string;
  closesAfterMidnight: boolean;
}): string {
  const range = `${formatTime(hours.openTime)}–${formatTime(hours.closeTime)}`;
  return hours.closesAfterMidnight ? `${range} (closes after midnight)` : range;
}

/** A local date-time without an offset, `YYYY-MM-DDTHH:mm:ss` (optionally with a fraction). */
export type LocalDateTime = string;

const kyivDateTimeFormatter = kyivFormatter({
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
  hourCycle: 'h23',
});

/** The current Europe/Kyiv wall-clock time, `YYYY-MM-DDTHH:mm:ss.fff`, whatever the browser's time zone. */
export function nowInKyiv(now: Date = new Date()): LocalDateTime {
  const parts = kyivDateTimeFormatter.formatToParts(now);
  const part = (type: Intl.DateTimeFormatPartTypes) => parts.find((p) => p.type === type)!.value;
  const ms = String(now.getUTCMilliseconds()).padStart(3, '0');
  return `${part('year')}-${part('month')}-${part('day')}T${part('hour')}:${part('minute')}:${part('second')}.${ms}`;
}

const LOCAL_DATE_TIME = /^(\d{4}-\d{2}-\d{2})T(\d{2}):(\d{2})(?::(\d{2})(?:\.(\d{1,7}))?)?$/;

/** A sortable key for a local date-time: missing seconds and fractions are filled with zeros. */
function localDateTimeKey(value: LocalDateTime): string {
  const match = LOCAL_DATE_TIME.exec(value);
  if (!match) throw new RangeError(`Not a local date-time: ${value}`);
  const [, date, hh, mm, ss = '00', fraction = ''] = match;
  return `${date}T${hh}:${mm}:${ss}.${fraction.padEnd(7, '0')}`;
}

/** Negative when `a` is earlier than `b`, zero when equal, positive when later. Both are wall-clock values. */
export function compareLocalDateTimes(a: LocalDateTime, b: LocalDateTime): number {
  const ka = localDateTimeKey(a);
  const kb = localDateTimeKey(b);
  return ka < kb ? -1 : ka > kb ? 1 : 0;
}
