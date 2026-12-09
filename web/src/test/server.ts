import { setupServer } from 'msw/node';

/** MSW server mocking the API at the network level. Tests add handlers with `server.use(...)`. */
export const server = setupServer();

/** Absolute URL of an API path as the app requests it (same origin, /api prefix). */
export const apiUrl = (path: string) => `${window.location.origin}/api${path}`;
