import { describe, expect, it } from 'vitest';
import { invalidDayViewParams, readDayViewParams, withDayViewChanges } from './dayViewParams';

const q = (s: string) => new URLSearchParams(s);
const TODAY = '2026-12-10';

describe('readDayViewParams', () => {
  it('uses defaults when the URL is empty', () => {
    expect(readDayViewParams(q(''), TODAY)).toEqual({ date: TODAY, status: undefined, page: 1, pageSize: 20 });
  });

  it('reads every valid value', () => {
    expect(readDayViewParams(q('date=2026-12-24&status=NoShow&page=3&pageSize=100'), TODAY)).toEqual({
      date: '2026-12-24',
      status: 'NoShow',
      page: 3,
      pageSize: 100,
    });
  });

  it.each([
    ['status=noshow', 'status'],
    ['status=', 'status'],
    ['page=0', 'page'],
    ['page=-1', 'page'],
    ['page=1.5', 'page'],
    ['page=abc', 'page'],
    ['page=02', 'page'],
    ['pageSize=0', 'pageSize'],
    ['pageSize=101', 'pageSize'],
    ['date=2026-02-30', 'date'],
  ])('ignores and reports the malformed %s', (search, name) => {
    expect(readDayViewParams(q(search), TODAY)).toEqual({ date: TODAY, status: undefined, page: 1, pageSize: 20 });
    expect(invalidDayViewParams(q(search))).toEqual([name]);
  });

  it('reports nothing for a valid or empty URL', () => {
    expect(invalidDayViewParams(q(''))).toEqual([]);
    expect(invalidDayViewParams(q('date=2026-12-10&status=Created&page=2&pageSize=1'))).toEqual([]);
  });
});

describe('withDayViewChanges', () => {
  const base = q('date=2026-12-10&status=Created&page=4&pageSize=50');

  it('changes the page and keeps the rest', () => {
    expect(withDayViewChanges(base, { page: 5 }).toString()).toBe('date=2026-12-10&status=Created&page=5&pageSize=50');
  });

  it('drops page 1 from the URL', () => {
    expect(withDayViewChanges(base, { page: 1 }).has('page')).toBe(false);
  });

  it.each([
    [{ status: 'Confirmed' as const }, 'date=2026-12-10&status=Confirmed&pageSize=50'],
    [{ status: null }, 'date=2026-12-10&pageSize=50'],
    [{ date: '2026-12-11' }, 'date=2026-12-11&status=Created&pageSize=50'],
    [{ pageSize: 10 }, 'date=2026-12-10&status=Created&pageSize=10'],
    [{ pageSize: 20 }, 'date=2026-12-10&status=Created'],
  ])('resets to page 1 on %j', (changes, expected) => {
    expect(withDayViewChanges(base, changes).toString()).toBe(expected);
  });

  it('does not modify its input', () => {
    withDayViewChanges(base, { page: 9 });
    expect(base.get('page')).toBe('4');
  });
});
