import { defineConfig } from '@playwright/test';
import { join } from 'node:path';
export default defineConfig({
  testDir: './tests', testMatch: 'remote.spec.ts', workers: 1, retries: 0,
  outputDir: join(process.env.POC_EVIDENCE_DIR ?? 'test-results', 'remote', 'artifacts'),
  timeout: 90_000, expect: { timeout: 20_000 },
  use: { channel: 'chrome', headless: true, ignoreHTTPSErrors: false, trace: 'retain-on-failure' },
});
