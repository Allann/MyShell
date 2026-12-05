import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './tests', testMatch: 'widget-boot.spec.ts', workers: 1, retries: 0,
  use: { channel: 'chrome', headless: true, ignoreHTTPSErrors: false },
});
