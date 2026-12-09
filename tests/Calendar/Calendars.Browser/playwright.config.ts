import { defineConfig } from "../../../src/Platform/Shell/node_modules/@playwright/test";
import { resolve } from "node:path";
export default defineConfig({
  testDir: ".",
  testMatch: "management.spec.ts",
  workers: 1,
  timeout: 45_000,
  outputDir:
    process.env.CALENDAR_EVIDENCE ??
    resolve(`../../../TestResults/${new Date().toLocaleDateString("en-CA", { timeZone: "Australia/Brisbane" })}`, `calendars-browser-${Date.now()}`),
  use: {
    channel: "chrome",
    headless: true,
    ignoreHTTPSErrors: false,
    baseURL: "http://localhost:5184",
    actionTimeout: 10_000,
    trace: "retain-on-failure",
  },
  webServer: {
    command:
      "node ../../../src/Platform/Shell/node_modules/vite/bin/vite.js ../../../src/Calendar/Calendars/wwwroot --host localhost --port 5184 --strictPort",
    url: "http://localhost:5184",
    reuseExistingServer: false,
  },
});
