import type { ReactNode } from 'react';
import { MantineProvider } from '@mantine/core';
import { Notifications } from '@mantine/notifications';
import { QueryClientProvider, type QueryClient } from '@tanstack/react-query';
import { theme } from './theme';

type Props = {
  queryClient: QueryClient;
  /**
   * Mantine's `'test'` environment, for jsdom. It turns off transitions, portals and Popover's
   * hide-when-detached check. jsdom has no layout, so that check would otherwise hide dropdowns
   * at random once floating-ui's async positioning finishes.
   */
  env?: 'default' | 'test';
  children: ReactNode;
};

/** Everything except the router, so tests can wrap a MemoryRouter around the same providers. */
export function AppProviders({ queryClient, env = 'default', children }: Props) {
  return (
    <MantineProvider theme={theme} env={env}>
      <Notifications position="top-right" />
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    </MantineProvider>
  );
}
