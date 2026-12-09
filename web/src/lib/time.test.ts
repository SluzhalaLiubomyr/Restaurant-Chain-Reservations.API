import { describe, expect, it } from 'vitest';
import {
  addDays,
  datePart,
  formatDate,
  formatDuration,
  formatOpeningHours,
  formatTime,
  isIsoDate,
  todayInKyiv,
  nowInKyiv,
  compareLocalDateTimes,
} from './time';

describe('todayInKyiv', () => {
  it('runs the tests in a browser zone far from Kyiv', () => {
    // vite.config.ts sets TZ for the test run; this guards that the setting took effect.
    expect(new Date('2026-12-10T02:00:00Z').getDate()).toBe(9);
    expect(Intl.DateTimeFormat().resolvedOptions().timeZone).toBe('America/Los_Angeles');
  });

  it('is already tomorrow in Kyiv while the browser zone and UTC are still on today', () => {
    // 22:30 UTC = 00:30 in Kyiv (UTC+2 in winter) = 14:30 in Los Angeles.
    expect(todayInKyiv(new Date('2026-12-09T22:30:00Z'))).toBe('2026-12-10');
  });

  it('is still today in Kyiv just before local midnight', () => {
    expect(todayInKyiv(new Date('2026-12-09T21:59:59Z'))).toBe('2026-12-09');
  });

  it('follows summer time (UTC+3)', () => {
    expect(todayInKyiv(new Date('2026-07-14T20:59:00Z'))).toBe('2026-07-14');
    expect(todayInKyiv(new Date('2026-07-14T21:00:00Z'))).toBe('2026-07-15');
  });

  it('crosses the new year', () => {
    expect(todayInKyiv(new Date('2026-12-31T22:00:00Z'))).toBe('2027-01-01');
  });
});

describe('isIsoDate', () => {
  it.each(['2026-12-09', '2028-02-29', '2026-01-01'])('accepts %s', (value) => {
    expect(isIsoDate(value)).toBe(true);
  });

  it.each(['', null, undefined, '2026-2-9', '2026-02-30', '2027-02-29', '2026-13-01', '09.12.2026', 'today'])(
    'rejects %s',
    (value) => {
      expect(isIsoDate(value)).toBe(false);
    },
  );
});

describe('addDays', () => {
  it('moves forward and back across month, year and leap-day boundaries', () => {
    expect(addDays('2026-12-09', 1)).toBe('2026-12-10');
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDays('2027-01-01', -1)).toBe('2026-12-31');
    expect(addDays('2028-02-28', 1)).toBe('2028-02-29');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
    expect(addDays('2026-12-09', 30)).toBe('2027-01-08');
  });

  it('is not affected by daylight saving changes', () => {
    expect(addDays('2026-03-29', 1)).toBe('2026-03-30');
    expect(addDays('2026-10-25', 1)).toBe('2026-10-26');
  });
});

describe('formatting', () => {
  it('formats a date in long English form', () => {
    expect(formatDate('2026-12-09')).toBe('Wednesday 9 December 2026');
  });

  it('formats times as 24-hour HH:mm without any zone conversion', () => {
    expect(formatTime('2026-12-09T19:30:00')).toBe('19:30');
    expect(formatTime('2026-12-10T00:15:00')).toBe('00:15');
    expect(formatTime('2026-12-09T23:45:00.000')).toBe('23:45');
    expect(formatTime('18:00:00')).toBe('18:00');
    expect(formatTime('09:05')).toBe('09:05');
  });

  it('takes the date part of a local date-time', () => {
    expect(datePart('2026-12-10T01:00:00')).toBe('2026-12-10');
  });

  it('formats durations', () => {
    expect(formatDuration(30)).toBe('30m');
    expect(formatDuration(90)).toBe('1h 30m');
    expect(formatDuration(120)).toBe('2h');
    expect(formatDuration(360)).toBe('6h');
  });

  it('formats opening hours and marks closing after midnight', () => {
    expect(formatOpeningHours({ openTime: '10:00:00', closeTime: '22:00:00', closesAfterMidnight: false })).toBe(
      '10:00–22:00',
    );
    expect(formatOpeningHours({ openTime: '18:00:00', closeTime: '02:00:00', closesAfterMidnight: true })).toBe(
      '18:00–02:00 (closes after midnight)',
    );
  });
});

describe('nowInKyiv', () => {
  it('gives the Kyiv wall clock, not the browser zone or UTC', () => {
    // 22:30:15.042 UTC = 00:30:15.042 next day in Kyiv (UTC+2).
    expect(nowInKyiv(new Date('2026-12-09T22:30:15.042Z'))).toBe('2026-12-10T00:30:15.042');
  });

  it('writes midnight as 00, not 24', () => {
    expect(nowInKyiv(new Date('2026-12-09T22:00:00Z'))).toBe('2026-12-10T00:00:00.000');
  });

  it('follows summer time (UTC+3)', () => {
    expect(nowInKyiv(new Date('2026-07-14T16:00:00Z'))).toBe('2026-07-14T19:00:00.000');
  });
});

describe('compareLocalDateTimes', () => {
  it('orders by date, then time, then fraction', () => {
    expect(compareLocalDateTimes('2026-12-09T23:59:59', '2026-12-10T00:00:00')).toBeLessThan(0);
    expect(compareLocalDateTimes('2026-12-10T19:00:00.001', '2026-12-10T19:00:00')).toBeGreaterThan(0);
    expect(compareLocalDateTimes('2026-12-10T19:00', '2026-12-10T19:00:00.0000000')).toBe(0);
  });

  it('rejects a value with an offset or in another form', () => {
    expect(() => compareLocalDateTimes('2026-12-10T19:00:00Z', '2026-12-10T19:00:00')).toThrow(RangeError);
    expect(() => compareLocalDateTimes('19:00', '2026-12-10T19:00:00')).toThrow(RangeError);
  });
});
