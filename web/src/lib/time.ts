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

// ---------------------------------------------------------------------------------------------
// Booking: start-time slots inside opening hours and the bookable window.
// ---------------------------------------------------------------------------------------------

/** Start times are offered in 15-minute steps. */
export const SLOT_STEP_MINUTES = 15;
/** A reservation can start at most 30 days after now (the API's booking window). */
export const BOOKING_HORIZON_DAYS = 30;
/** Visit length limits and default, in minutes, as the API enforces them. */
export const MIN_DURATION_MINUTES = 30;
export const MAX_DURATION_MINUTES = 360;
export const DEFAULT_DURATION_MINUTES = 120;

const MINUTES_PER_DAY = 24 * 60;

export type OpeningHours = {
  /** `HH:mm[:ss]` */
  openTime: string;
  /** `HH:mm[:ss]` */
  closeTime: string;
  closesAfterMidnight: boolean;
};

/** Minutes since midnight of a time of day, `HH:mm[:ss]`. */
function minutesOfDay(time: string): number {
  const match = /^(\d{2}):(\d{2})(?::\d{2}(?:\.\d+)?)?$/.exec(time);
  if (!match) throw new RangeError(`Not a time of day: ${time}`);
  return Number(match[1]) * 60 + Number(match[2]);
}

const pad2 = (n: number) => String(n).padStart(2, '0');

/**
 * The local date-time `minutes` after midnight of `date`, `YYYY-MM-DDTHH:mm:00`.
 * Values of a day or more roll over to the following days.
 */
function atMinutes(date: IsoDate, minutes: number): LocalDateTime {
  const days = Math.floor(minutes / MINUTES_PER_DAY);
  const rest = minutes - days * MINUTES_PER_DAY;
  return `${addDays(date, days)}T${pad2(Math.floor(rest / 60))}:${pad2(rest % 60)}:00`;
}

/**
 * The `startsAt` value the API expects: Kyiv wall-clock time with no offset, `YYYY-MM-DDTHH:mm:00`.
 * `time` is `HH:mm` or `HH:mm:ss` (seconds are dropped).
 */
export function buildStartsAt(date: IsoDate, time: string): LocalDateTime {
  if (!isIsoDate(date)) throw new RangeError(`Not a date: ${date}`);
  return atMinutes(date, minutesOfDay(time));
}

/**
 * The daily opening window, as minutes from the midnight of the day it opens. The end can pass
 * 24:00 for a restaurant that closes after midnight. Equal open and close times mean open around
 * the clock (the API treats them that way).
 */
export function openingWindow(hours: OpeningHours): { opensAt: number; closesAt: number; aroundTheClock: boolean } {
  const open = minutesOfDay(hours.openTime);
  const close = minutesOfDay(hours.closeTime);
  if (open === close) return { opensAt: 0, closesAt: MINUTES_PER_DAY, aroundTheClock: true };
  const length = close > open ? close - open : MINUTES_PER_DAY - (open - close);
  return { opensAt: open, closesAt: open + length, aroundTheClock: false };
}

/** The latest start the API accepts now: exactly 30 days after now, wall-clock. */
export function latestBookableStart(now: LocalDateTime): LocalDateTime {
  return `${addDays(datePart(now), BOOKING_HORIZON_DAYS)}${now.slice(10)}`;
}

/** True when a start lies in the booking window: not before now and at most 30 days after it. */
export function isWithinBookingWindow(startsAt: LocalDateTime, now: LocalDateTime): boolean {
  return compareLocalDateTimes(startsAt, now) >= 0 && compareLocalDateTimes(startsAt, latestBookableStart(now)) <= 0;
}

export type TimeSlot = {
  /** The real start, `YYYY-MM-DDTHH:mm:00`. After midnight it is on the next calendar day. */
  startsAt: LocalDateTime;
  /** Minutes from midnight of the selected day; 24:00 and later are after midnight. */
  offsetMinutes: number;
  /** `HH:mm` */
  time: string;
  /** True for a start after midnight that belongs to the selected day's opening (overnight restaurants). */
  afterMidnight: boolean;
};

/**
 * The start times on `date` for a visit of `durationMinutes`: every 15 minutes from opening, as long as the
 * whole visit ends by closing. For a restaurant that closes after midnight the list carries on past midnight,
 * and those starts belong to `date`'s opening (their `startsAt` is on the next calendar day). An around-the-clock
 * restaurant offers the whole of `date`. With `now`, starts outside the booking window are left out.
 */
export function startTimeSlots(options: {
  date: IsoDate;
  hours: OpeningHours;
  durationMinutes: number;
  now?: LocalDateTime;
}): TimeSlot[] {
  const { date, hours, durationMinutes, now } = options;
  const window = openingWindow(hours);
  const first = Math.ceil(window.opensAt / SLOT_STEP_MINUTES) * SLOT_STEP_MINUTES;
  // Around the clock, any visit fits; only the day's own starts are listed.
  const last = window.aroundTheClock ? MINUTES_PER_DAY - SLOT_STEP_MINUTES : window.closesAt - durationMinutes;
  const slots: TimeSlot[] = [];
  for (let offset = first; offset <= last; offset += SLOT_STEP_MINUTES) {
    const startsAt = atMinutes(date, offset);
    if (now && !isWithinBookingWindow(startsAt, now)) continue;
    slots.push({ startsAt, offsetMinutes: offset, time: formatTime(startsAt), afterMidnight: offset >= MINUTES_PER_DAY });
  }
  return slots;
}

/**
 * The days a booking can be searched for: today (Kyiv) through today + 30 days. For a restaurant that closes
 * after midnight, yesterday stays bookable while its opening, which runs past midnight, still has a start ahead.
 */
export function bookableDateRange(now: LocalDateTime, hours?: OpeningHours): { minDate: IsoDate; maxDate: IsoDate } {
  const today = datePart(now);
  const maxDate = addDays(today, BOOKING_HORIZON_DAYS);
  const yesterday = addDays(today, -1);
  const yesterdayStillOpen =
    hours !== undefined &&
    startTimeSlots({ date: yesterday, hours, durationMinutes: MIN_DURATION_MINUTES, now }).length > 0;
  return { minDate: yesterdayStillOpen ? yesterday : today, maxDate };
}

/** True when `date` lies in the range, both ends included. */
export function isDateInRange(date: IsoDate, range: { minDate: IsoDate; maxDate: IsoDate }): boolean {
  return date >= range.minDate && date <= range.maxDate;
}

/**
 * The day whose opening a start belongs to, and the start as minutes from that day's midnight (the form the
 * start-time picker uses). For a restaurant that closes after midnight, a start in the small hours before
 * closing belongs to the evening before: 01:00 on the 11th is the 10th's opening, 25 × 60 minutes in.
 */
export function openingDayOf(startsAt: LocalDateTime, hours: OpeningHours): { date: IsoDate; offsetMinutes: number } {
  const date = datePart(startsAt);
  const minutes = minutesOfDay(startsAt.slice(11));
  const window = openingWindow(hours);
  const morningClose = window.closesAt - MINUTES_PER_DAY;
  if (!window.aroundTheClock && morningClose > 0 && minutes < morningClose && minutes < window.opensAt) {
    return { date: addDays(date, -1), offsetMinutes: minutes + MINUTES_PER_DAY };
  }
  return { date, offsetMinutes: minutes };
}
