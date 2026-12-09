import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: '../../../tests/Platform/Shell',
  outputDir: process.env.SHELL_EVIDENCE ?? `../../../TestResults/2026-12-05/shell-${Date.now()}`,
  workers: 1, retries: 0, timeout: 30_000,
  use: { channel: 'chrome', headless: true, ignoreHTTPSErrors: false, baseURL: 'http://localhost:5178', trace: 'retain-on-failure' },
  webServer: { command: 'npm run dev -- --host localhost --port 5178 --strictPort', url: 'http://localhost:5178', reuseExistingServer: false },
});
