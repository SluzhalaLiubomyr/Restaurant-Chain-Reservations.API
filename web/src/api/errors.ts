/**
 * Typed error for every failed API call. The API answers errors with ProblemDetails
 * (RFC 9457): `title`, `detail`, `status`, a `traceId` extension, and `errors` for 400s.
 */
export type FieldErrors = Record<string, string[]>;

export type ApiErrorKind = 'http' | 'network';

export class ApiError extends Error {
  readonly kind: ApiErrorKind;
  /** HTTP status; 0 when the server could not be reached. */
  readonly status: number;
  readonly title: string | undefined;
  readonly detail: string | undefined;
  /** 400 validation errors keyed by camelCase field name (e.g. `startsAt`). */
  readonly fieldErrors: FieldErrors;
  readonly traceId: string | undefined;

  constructor(init: {
    kind: ApiErrorKind;
    status: number;
    title?: string;
    detail?: string;
    fieldErrors?: FieldErrors;
    traceId?: string;
    cause?: unknown;
  }) {
    super(init.detail ?? init.title ?? `Request failed (${init.status})`, { cause: init.cause });
    this.name = 'ApiError';
    this.kind = init.kind;
    this.status = init.status;
    this.title = init.title;
    this.detail = init.detail;
    this.fieldErrors = init.fieldErrors ?? {};
    this.traceId = init.traceId;
  }

  get isValidation() {
    return this.status === 400;
  }
  get isNotFound() {
    return this.status === 404;
  }
  get isConflict() {
    return this.status === 409;
  }
  get isBusinessRule() {
    return this.status === 422;
  }
  get isServerOrNetwork() {
    return this.kind === 'network' || this.status >= 500;
  }
}

export function isApiError(error: unknown): error is ApiError {
  return error instanceof ApiError;
}

/** Builds an ApiError from a non-2xx response and its body (parsed JSON, text, or nothing). */
export function apiErrorFromResponse(response: Response, body: unknown): ApiError {
  const problem = isRecord(body) ? body : {};
  return new ApiError({
    kind: 'http',
    status: response.status,
    title: asString(problem.title) ?? (response.statusText || undefined),
    detail: asString(problem.detail),
    fieldErrors: normalizeFieldErrors(problem.errors),
    traceId: asString(problem.traceId),
  });
}

export function networkError(cause: unknown): ApiError {
  return new ApiError({
    kind: 'network',
    status: 0,
    title: 'Network error',
    detail: 'Could not reach the server. Check your connection and try again.',
    cause,
  });
}

/**
 * ASP.NET Core keys field errors by the C# member name ("StartsAt") or a JSON path ("$.startsAt").
 * The UI's form fields use the JSON (camelCase) names, so keys are normalised to those.
 */
function normalizeFieldErrors(errors: unknown): FieldErrors {
  if (!isRecord(errors)) return {};
  const result: FieldErrors = {};
  for (const [key, value] of Object.entries(errors)) {
    const messages = Array.isArray(value) ? value.filter((m): m is string => typeof m === 'string') : [];
    if (messages.length === 0) continue;
    const field = toCamelCase(key.replace(/^\$\.?/, ''));
    result[field] = [...(result[field] ?? []), ...messages];
  }
  return result;
}

function toCamelCase(key: string) {
  return key.length === 0 ? key : key[0]!.toLowerCase() + key.slice(1);
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function asString(value: unknown): string | undefined {
  return typeof value === 'string' && value.length > 0 ? value : undefined;
}

/** A readable, one-line message for a failed request, following the UI's error contract. */
export function describeError(error: unknown): string {
  if (!isApiError(error)) return 'Something went wrong. Please try again.';
  if (error.kind === 'network') return error.detail!;
  switch (error.status) {
    case 400:
      return error.detail ?? 'Some fields are invalid. Check the form and try again.';
    case 404:
      return error.detail ?? 'The requested item was not found.';
    case 409:
      return error.detail ?? 'The data was changed by someone else. It has been reloaded; please try again.';
    case 422:
      return error.detail ?? error.title ?? 'The request breaks a business rule.';
    default:
      return error.status >= 500
        ? 'The server ran into a problem. Please try again.'
        : (error.detail ?? error.title ?? `Request failed (${error.status}).`);
  }
}
