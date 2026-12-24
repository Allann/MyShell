import { defineConfig } from "../../../src/Platform/Shell/node_modules/@playwright/test";
import { resolve } from "node:path";
const evidence = process.env.CALENDAR_EVIDENCE ?? resolve(
  `../../../TestResults/${new Date().toLocaleDateString("en-CA", { timeZone: "Australia/Brisbane" })}`,
  `calendars-real-${Date.now()}`,
);
export default defineConfig({
  testDir: ".",
  testMatch: "real.spec.ts",
  workers: 1,
  timeout: 60_000,
  outputDir: evidence,
  use: {
    channel: "chrome",
    headless: true,
    baseURL: "http://localhost:5185",
    actionTimeout: 10_000,
    trace: "retain-on-failure",
  },
  webServer: {
    command:
      "dotnet run --no-build --no-launch-profile --project ../../../src/Calendar/Calendars/Calendars.csproj --urls http://localhost:5185",
    url: "http://localhost:5185/health",
    reuseExistingServer: false,
    env: {
      MYSHELL_STANDALONE: "true",
      CALENDARS_DATA_PATH: resolve(evidence, "catalog.db"),
      MYSHELL_SHELL_ORIGIN: "http://localhost:5185",
    },
  },
});
