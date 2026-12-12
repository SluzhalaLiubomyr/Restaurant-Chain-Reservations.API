import { describe, expect, it } from 'vitest';
import {
  bookableDateRange,
  buildStartsAt,
  isDateInRange,
  isWithinBookingWindow,
  latestBookableStart,
  openingDayOf,
  openingWindow,
  startTimeSlots,
} from './time';

const daytime = { openTime: '10:00:00', closeTime: '22:00:00', closesAfterMidnight: false };
const overnight = { openTime: '18:00:00', closeTime: '02:00:00', closesAfterMidnight: true };
const aroundTheClock = { openTime: '00:00:00', closeTime: '00:00:00', closesAfterMidnight: true };

const times = (slots: { time: string }[]) => slots.map((s) => s.time);

describe('buildStartsAt', () => {
  it('joins a date and a time without an offset', () => {
    expect(buildStartsAt('2026-12-10', '19:30')).toBe('2026-12-10T19:30:00');
  });

  it('drops seconds', () => {
    expect(buildStartsAt('2026-12-10', '07:05:59')).toBe('2026-12-10T07:05:00');
  });

  it('never adds a zone designator or offset', () => {
    expect(buildStartsAt('2026-03-29', '03:30')).toMatch(/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}$/);
  });

  it('rejects malformed input', () => {
    expect(() => buildStartsAt('2026-02-30', '10:00')).toThrow(RangeError);
    expect(() => buildStartsAt('2026-12-10', '7:00')).toThrow(RangeError);
  });
});

describe('openingWindow', () => {
  it('is the plain range for a restaurant that closes the same day', () => {
    expect(openingWindow(daytime)).toEqual({ opensAt: 600, closesAt: 1320, aroundTheClock: false });
  });

  it('runs past 24:00 for a restaurant that closes after midnight', () => {
    expect(openingWindow(overnight)).toEqual({ opensAt: 1080, closesAt: 1560, aroundTheClock: false });
  });

  it('is the whole day when opening and closing times are equal', () => {
    expect(openingWindow(aroundTheClock)).toEqual({ opensAt: 0, closesAt: 1440, aroundTheClock: true });
  });
});

describe('startTimeSlots', () => {
  it('offers 15-minute steps from opening until the visit would end after closing', () => {
    const slots = startTimeSlots({ date: '2026-12-10', hours: daytime, durationMinutes: 120 });
    expect(slots[0]).toEqual({ startsAt: '2026-12-10T10:00:00', offsetMinutes: 600, time: '10:00', afterMidnight: false });
    expect(times(slots).slice(0, 4)).toEqual(['10:00', '10:15', '10:30', '10:45']);
    // 20:00 + 2h ends exactly at closing, which is allowed; 20:15 would end after it.
    expect(slots.at(-1)!.time).toBe('20:00');
    expect(slots).toHaveLength(41);
  });

  it('depends on the duration', () => {
    expect(startTimeSlots({ date: '2026-12-10', hours: daytime, durationMinutes: 30 }).at(-1)!.time).toBe('21:30');
    expect(startTimeSlots({ date: '2026-12-10', hours: daytime, durationMinutes: 360 }).at(-1)!.time).toBe('16:00');
  });

  it('is empty when the visit is longer than the opening', () => {
    const short = { openTime: '12:00:00', closeTime: '14:00:00', closesAfterMidnight: false };
    expect(startTimeSlots({ date: '2026-12-10', hours: short, durationMinutes: 180 })).toEqual([]);
  });

  it('rounds an off-grid opening time up to the next quarter hour', () => {
    const odd = { openTime: '10:10:00', closeTime: '22:00:00', closesAfterMidnight: false };
    expect(times(startTimeSlots({ date: '2026-12-10', hours: odd, durationMinutes: 60 })).slice(0, 2)).toEqual(['10:15', '10:30']);
  });

  it('carries on past midnight for an overnight restaurant, on the next calendar day', () => {
    const slots = startTimeSlots({ date: '2026-12-10', hours: overnight, durationMinutes: 60 });
    expect(slots[0]!.startsAt).toBe('2026-12-10T18:00:00');
    const midnight = slots.find((s) => s.offsetMinutes === 1440)!;
    expect(midnight).toEqual({ startsAt: '2026-12-11T00:00:00', offsetMinutes: 1440, time: '00:00', afterMidnight: true });
    // 01:00 + 1h ends exactly at the 02:00 closing.
    expect(slots.at(-1)).toEqual({ startsAt: '2026-12-11T01:00:00', offsetMinutes: 1500, time: '01:00', afterMidnight: true });
    expect(slots.filter((s) => s.afterMidnight).map((s) => s.time)).toEqual(['00:00', '00:15', '00:30', '00:45', '01:00']);
  });

  it('does not offer the early-morning hours of the day itself for an overnight restaurant (they belong to the day before)', () => {
    const slots = startTimeSlots({ date: '2026-12-10', hours: overnight, durationMinutes: 30 });
    expect(slots.some((s) => s.startsAt.startsWith('2026-12-10T0'))).toBe(false);
  });

  it('rolls an after-midnight start over the end of a month and a year', () => {
    const slots = startTimeSlots({ date: '2026-12-31', hours: overnight, durationMinutes: 60 });
    expect(slots.at(-1)!.startsAt).toBe('2027-01-01T01:00:00');
  });

  it('offers the whole day around the clock', () => {
    const slots = startTimeSlots({ date: '2026-12-10', hours: aroundTheClock, durationMinutes: 360 });
    expect(slots).toHaveLength(96);
    expect(slots[0]!.startsAt).toBe('2026-12-10T00:00:00');
    expect(slots.at(-1)!.startsAt).toBe('2026-12-10T23:45:00');
    expect(slots.some((s) => s.afterMidnight)).toBe(false);
  });

  it('leaves out starts already in the past, keeping the start that is exactly now', () => {
    const slots = startTimeSlots({ date: '2026-12-10', hours: daytime, durationMinutes: 60, now: '2026-12-10T12:15:00.000' });
    expect(slots[0]!.time).toBe('12:15');
    const later = startTimeSlots({ date: '2026-12-10', hours: daytime, durationMinutes: 60, now: '2026-12-10T12:15:00.001' });
    expect(later[0]!.time).toBe('12:30');
  });

  it('keeps the after-midnight starts of yesterday\'s opening that are still ahead', () => {
    const slots = startTimeSlots({ date: '2026-12-09', hours: overnight, durationMinutes: 30, now: '2026-12-10T00:40:00.000' });
    expect(times(slots)).toEqual(['00:45', '01:00', '01:15', '01:30']);
  });

  it('leaves out starts more than 30 days ahead, keeping the one exactly 30 days ahead', () => {
    const slots = startTimeSlots({ date: '2027-01-09', hours: daytime, durationMinutes: 60, now: '2026-12-10T14:00:00.000' });
    expect(slots.at(-1)!.startsAt).toBe('2027-01-09T14:00:00');
    expect(startTimeSlots({ date: '2027-01-10', hours: daytime, durationMinutes: 60, now: '2026-12-10T14:00:00.000' })).toEqual([]);
  });
});

describe('booking window', () => {
  const now = '2026-12-10T14:00:00.000';

  it('ends exactly 30 days after now, wall-clock', () => {
    expect(latestBookableStart(now)).toBe('2027-01-09T14:00:00.000');
  });

  it('includes both edges', () => {
    expect(isWithinBookingWindow('2026-12-10T14:00:00', now)).toBe(true);
    expect(isWithinBookingWindow('2027-01-09T14:00:00', now)).toBe(true);
  });

  it('excludes the past and anything later than 30 days ahead', () => {
    expect(isWithinBookingWindow('2026-12-10T13:59:00', now)).toBe(false);
    expect(isWithinBookingWindow('2027-01-09T14:15:00', now)).toBe(false);
  });
});

describe('bookableDateRange', () => {
  it('runs from today to today + 30 days', () => {
    expect(bookableDateRange('2026-12-10T14:00:00.000', daytime)).toEqual({ minDate: '2026-12-10', maxDate: '2027-01-09' });
    expect(bookableDateRange('2026-12-10T14:00:00.000')).toEqual({ minDate: '2026-12-10', maxDate: '2027-01-09' });
  });

  it('crosses the end of the year and of February', () => {
    expect(bookableDateRange('2026-12-31T12:00:00.000').maxDate).toBe('2027-01-30');
    expect(bookableDateRange('2028-02-01T12:00:00.000').maxDate).toBe('2028-03-02');
  });

  it('keeps yesterday open after midnight while its overnight opening still has a start ahead', () => {
    expect(bookableDateRange('2026-12-10T00:40:00.000', overnight).minDate).toBe('2026-12-09');
  });

  it('drops yesterday once its overnight opening has no start left', () => {
    // The last 30-minute visit starts at 01:30.
    expect(bookableDateRange('2026-12-10T01:30:00.000', overnight).minDate).toBe('2026-12-09');
    expect(bookableDateRange('2026-12-10T01:31:00.000', overnight).minDate).toBe('2026-12-10');
  });

  it('never keeps yesterday for a restaurant that closes before midnight', () => {
    expect(bookableDateRange('2026-12-10T00:40:00.000', daytime).minDate).toBe('2026-12-10');
  });

  it('includes both ends', () => {
    const range = { minDate: '2026-12-10', maxDate: '2027-01-09' };
    expect(isDateInRange('2026-12-10', range)).toBe(true);
    expect(isDateInRange('2027-01-09', range)).toBe(true);
    expect(isDateInRange('2026-12-09', range)).toBe(false);
    expect(isDateInRange('2027-01-10', range)).toBe(false);
  });
});

describe('openingDayOf', () => {
  it('keeps a daytime start on its own date', () => {
    expect(openingDayOf('2026-12-10T19:30:00', daytime)).toEqual({ date: '2026-12-10', offsetMinutes: 19 * 60 + 30 });
    expect(openingDayOf('2026-12-10T10:00:00', daytime)).toEqual({ date: '2026-12-10', offsetMinutes: 600 });
  });

  it('puts an after-midnight start of an overnight restaurant on the evening before', () => {
    expect(openingDayOf('2026-12-11T01:00:00', overnight)).toEqual({ date: '2026-12-10', offsetMinutes: 25 * 60 });
    expect(openingDayOf('2026-12-11T00:00:00', overnight)).toEqual({ date: '2026-12-10', offsetMinutes: 24 * 60 });
    // Across a month and a year boundary.
    expect(openingDayOf('2027-01-01T00:30:00', overnight)).toEqual({ date: '2026-12-31', offsetMinutes: 24 * 60 + 30 });
  });

  it('keeps an overnight restaurant evening start on its own date', () => {
    expect(openingDayOf('2026-12-10T18:00:00', overnight)).toEqual({ date: '2026-12-10', offsetMinutes: 18 * 60 });
    expect(openingDayOf('2026-12-10T23:45:00', overnight)).toEqual({ date: '2026-12-10', offsetMinutes: 23 * 60 + 45 });
  });

  it('keeps an around-the-clock start on its own date', () => {
    expect(openingDayOf('2026-12-11T01:00:00', aroundTheClock)).toEqual({ date: '2026-12-11', offsetMinutes: 60 });
  });

  it('round-trips with the start-time slots', () => {
    for (const slot of startTimeSlots({ date: '2026-12-10', hours: overnight, durationMinutes: 60 })) {
      expect(openingDayOf(slot.startsAt, overnight)).toEqual({ date: '2026-12-10', offsetMinutes: slot.offsetMinutes });
    }
  });
});
