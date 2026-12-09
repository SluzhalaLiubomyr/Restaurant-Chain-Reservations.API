import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { apiUrl, server } from '../test/server';
import { ApiError, describeError } from './errors';
import { listRestaurants } from './restaurants';

const problem = (status: number, title: string, detail?: string, extra: object = {}) =>
  HttpResponse.json(
    { type: 'https://tools.ietf.org/html/rfc9110', title, status, detail, traceId: '00-abc-01', ...extra },
    { status, headers: { 'Content-Type': 'application/problem+json' } },
  );

async function failureOf(promise: Promise<unknown>): Promise<ApiError> {
  const error = await promise.then(
    () => {
      throw new Error('expected the call to fail');
    },
    (e: unknown) => e,
  );
  expect(error).toBeInstanceOf(ApiError);
  return error as ApiError;
}

describe('API fetch wrapper', () => {
  it('returns data on success, calling the API through the /api prefix', async () => {
    server.use(
      http.get(apiUrl('/restaurants'), () =>
        HttpResponse.json([
          { id: 1, name: 'Smak Kyiv', address: 'Sobornyi St, 44', openTime: '09:00:00', closeTime: '00:00:00', closesAfterMidnight: true },
        ]),
      ),
    );

    const list = await listRestaurants();

    expect(list).toHaveLength(1);
    expect(list[0]!.name).toBe('Smak Kyiv');
  });

  it('parses 400 validation errors into camelCase field errors', async () => {
    server.use(
      http.get(apiUrl('/restaurants'), () =>
        problem(400, 'One or more validation errors occurred.', undefined, {
          errors: { StartsAt: ['The StartsAt field is required.'], '$.guestCount': ['Invalid number.'] },
        }),
      ),
    );

    const error = await failureOf(listRestaurants());

    expect(error.kind).toBe('http');
    expect(error.status).toBe(400);
    expect(error.isValidation).toBe(true);
    expect(error.title).toBe('One or more validation errors occurred.');
    expect(error.fieldErrors).toEqual({
      startsAt: ['The StartsAt field is required.'],
      guestCount: ['Invalid number.'],
    });
    expect(error.traceId).toBe('00-abc-01');
  });

  it('parses 404 ProblemDetails', async () => {
    server.use(http.get(apiUrl('/restaurants'), () => problem(404, 'Not found', "Restaurant with id '9' was not found.")));

    const error = await failureOf(listRestaurants());

    expect(error.isNotFound).toBe(true);
    expect(error.detail).toBe("Restaurant with id '9' was not found.");
    expect(error.fieldErrors).toEqual({});
  });

  it('parses 409 ProblemDetails', async () => {
    server.use(
      http.get(apiUrl('/restaurants'), () =>
        problem(409, 'Conflicting booking', 'The table is already booked for an overlapping time slot.'),
      ),
    );

    const error = await failureOf(listRestaurants());

    expect(error.isConflict).toBe(true);
    expect(error.title).toBe('Conflicting booking');
    expect(describeError(error)).toBe('The table is already booked for an overlapping time slot.');
  });

  it('parses 422 ProblemDetails and shows the detail as is', async () => {
    server.use(
      http.get(apiUrl('/restaurants'), () =>
        problem(422, 'Business rule violated', 'The visit must fit within the opening hours.'),
      ),
    );

    const error = await failureOf(listRestaurants());

    expect(error.isBusinessRule).toBe(true);
    expect(describeError(error)).toBe('The visit must fit within the opening hours.');
    expect(error.traceId).toBe('00-abc-01');
  });

  it('turns a network failure into a network ApiError', async () => {
    server.use(http.get(apiUrl('/restaurants'), () => HttpResponse.error()));

    const error = await failureOf(listRestaurants());

    expect(error.kind).toBe('network');
    expect(error.status).toBe(0);
    expect(error.isServerOrNetwork).toBe(true);
    expect(describeError(error)).toMatch(/could not reach the server/i);
  });

  it('handles a non-JSON 5xx body (e.g. a proxy error page)', async () => {
    server.use(
      http.get(apiUrl('/restaurants'), () =>
        new HttpResponse('<html>502 Bad Gateway</html>', { status: 502, headers: { 'Content-Type': 'text/html' } }),
      ),
    );

    const error = await failureOf(listRestaurants());

    expect(error.status).toBe(502);
    expect(error.isServerOrNetwork).toBe(true);
    expect(error.detail).toBeUndefined();
    expect(describeError(error)).toMatch(/server ran into a problem/i);
  });
});
