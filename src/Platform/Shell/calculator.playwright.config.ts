import { defineConfig } from '@playwright/test';
export default defineConfig({
  testDir: '../../../tests/Calculator/Calculator.Browser', workers: 1,
  outputDir: `../../../TestResults/2026-12-05/calculator-browser-${Date.now()}`,
  use: { channel: 'chrome', headless: true, baseURL: 'http://localhost:5180' },
  webServer: [
    { env: { MYSHELL_SHELL_ORIGIN: 'http://127.0.0.1:5181' }, command: 'dotnet run --project ../Calculator --no-launch-profile --urls http://localhost:5180', url: 'http://localhost:5180/health', reuseExistingServer: false },
    { command: 'node ../../../tests/Calculator/Calculator.Browser/stub-shell.mjs 5181 http://localhost:5180', url: 'http://127.0.0.1:5181/health', reuseExistingServer: false },
  ],
});
