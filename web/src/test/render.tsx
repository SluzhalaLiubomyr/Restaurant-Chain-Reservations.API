import type { ReactElement } from 'react';
import { render } from '@testing-library/react';
import { QueryClient } from '@tanstack/react-query';
import { MemoryRouter, useLocation, useNavigate } from 'react-router';
import { AppProviders } from '../app/AppProviders';
import { AppRoutes } from '../app/AppRoutes';

export function createTestQueryClient() {
  return new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
}

/** Renders the whole app (all routes) at `route`, with fresh providers. */
export function renderApp(route = '/', ui: ReactElement = <AppRoutes />) {
  const queryClient = createTestQueryClient();
  return {
    queryClient,
    ...render(
      <AppProviders queryClient={queryClient} env="test">
        <MemoryRouter initialEntries={[route]}>
          {ui}
          <RouterProbe />
        </MemoryRouter>
      </AppProviders>,
    ),
  };
}

/** Exposes the current URL and a browser-like back button to tests. */
function RouterProbe() {
  const location = useLocation();
  const navigate = useNavigate();
  return (
    <div hidden>
      <output data-testid="location">{location.pathname + location.search}</output>
      <button type="button" data-testid="history-back" onClick={() => void navigate(-1)} />
    </div>
  );
}
