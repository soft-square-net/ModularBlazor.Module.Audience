import { defineConfig } from '@playwright/test';

// One worker, no retries: the tests share the lab's servers (and their state) on purpose.
export default defineConfig({
  testDir: '.',
  testMatch: '*.spec.mjs',
  workers: 1,
  retries: 0,
  timeout: 30_000,
  reporter: [['list']],
  use: { browserName: 'chromium', headless: true },
});
