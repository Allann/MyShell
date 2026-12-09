import { defineConfig } from "../../../src/Platform/Shell/node_modules/@playwright/test";
export default defineConfig({
  testDir: ".",
  testMatch: "platform.spec.ts",
  workers: 1,
  timeout: 240_000,
  retries: 0,
  outputDir: process.env.CALENDAR_EVIDENCE ?? `../../../TestResults/${new Date().toLocaleDateString("en-CA", { timeZone: "Australia/Brisbane" })}/calendars-platform-${Date.now()}`,
  use: {
    channel: "chrome",
    headless: true,
    ignoreHTTPSErrors: false,
    actionTimeout: 15_000,
    trace: "retain-on-failure",
  },
});
