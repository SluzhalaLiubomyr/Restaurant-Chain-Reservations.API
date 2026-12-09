/// <reference types="vitest/config" />
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// The API's Development address (launchSettings "http" profile). Override with API_URL.
const apiUrl = process.env.API_URL ?? 'http://localhost:5080';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    // The browser only ever calls /api on this origin, so the API needs no CORS.
    // The API's routes have no prefix, so /api is stripped before forwarding.
    proxy: {
      '/api': {
        target: apiUrl,
        changeOrigin: true,
        rewrite: (path) => path.replace(/^\/api/, ''),
      },
    },
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/test/setup.ts'],
    css: false,
    // A browser zone far from Kyiv, so tests prove the UI does not depend on the device's zone.
    env: { TZ: 'America/Los_Angeles' },
  },
});
