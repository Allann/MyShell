import { defineConfig } from '@playwright/test';
import { join } from 'node:path';

export default defineConfig({
  testDir: './tests', testMatch: 'shell-ui.spec.ts', workers: 1, retries: 0,
  outputDir: join(process.env.POC_EVIDENCE_DIR ?? 'test-results', 'ui', 'artifacts'),
  use: { channel: 'chrome', headless: true, baseURL: 'http://127.0.0.1:6174' },
  webServer: { command: 'npx vite --host 127.0.0.1 --port 6174 --strictPort', url: 'http://127.0.0.1:6174' },
});
