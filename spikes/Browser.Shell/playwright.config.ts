import { defineConfig } from '@playwright/test';
import { join } from 'node:path';

export default defineConfig({
  testDir: './tests',
  outputDir: join(process.env.POC_EVIDENCE_DIR ?? 'test-results', 'local', 'artifacts'),
  testMatch: ['browser.spec.ts', 'widget-boot.spec.ts'],
  workers: 1,
  retries: 0,
  timeout: 90_000,
  expect: { timeout: 15_000 },
  use: { channel: 'chrome', headless: true, ignoreHTTPSErrors: false, trace: 'retain-on-failure' },
});
