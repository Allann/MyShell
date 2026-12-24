import {
  test,
  expect,
  type Page,
} from "../../../src/Platform/Shell/node_modules/@playwright/test";
import { createServer } from "node:http";

export async function mockService(
  page: Page,
  shellOrigin = "http://localhost:5184",
) {
  const records: Record<string, any[]> = {
    calendars: [],
    jurisdictions: [],
    "holiday-definitions": [],
    "calendar-holidays": [],
  };
  let conflict = false;
  let sequence = 0;
  await page.route("**/presentation/bootstrap", (route) =>
    route.fulfill({ json: { shellOrigin } }),
  );
  await page.route("**/api/**", (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const parts = url.pathname.split("/").filter(Boolean);
    const resource = parts[1];
    const id = parts[2];
    if (resource === "me") return route.fulfill({ json: { canChange: true } });
    if (id === "preview")
      return route.fulfill({
        json: {
          items: [
            {
              year: 2026,
              calculatedDate: "2026-02-17",
              observedDate: "2026-02-17",
              isSubstitute: false,
              calculationMethod: "Chinese lunar",
            },
          ],
        },
      });
    if (id === "generate")
      return route.fulfill({ json: { items: [], conflicts: [] } });
    if (parts[3] === "dates")
      return route.fulfill({
        json: {
          calendar: records.calendars.find((record) => record.id === id),
          items: [
            {
              date: "2027-12-25",
              isWorkingDay: false,
              holidays: [
                {
                  name: "Fixture holiday",
                  calculatedDate: "2027-12-25",
                  observedDate: "2027-12-25",
                  source: "public",
                },
              ],
            },
          ],
          conflicts: [],
        },
      });
    const values = records[resource] ?? [];
    if (request.method() === "GET")
      return route.fulfill({
        json: id
          ? values.find((record) => record.id === id)
          : {
              items: values.filter((record) =>
                record.name
                  .toLowerCase()
                  .includes(
                    (url.searchParams.get("search") ?? "").toLowerCase(),
                  ),
              ),
              total: values.length,
              page: 1,
              pageSize: 50,
            },
      });
    if (request.method() === "PUT" && conflict)
      return route.fulfill({
        status: 409,
        json: {
          title: "Another editor has changed this record.",
          code: "stale_version",
        },
      });
    if (request.method() === "DELETE") {
      records[resource] = values.filter((record) => record.id !== id);
      return route.fulfill({ status: 204 });
    }
    const value = {
      ...request.postDataJSON(),
      id: id ?? `record-${++sequence}`,
      version: (values.find((record) => record.id === id)?.version ?? 0) + 1,
    };
    records[resource] = [
      ...values.filter((record) => record.id !== value.id),
      value,
    ];
    return route.fulfill({ status: id ? 200 : 201, json: value });
  });
  return {
    records,
    conflict: () => {
      conflict = true;
    },
  };
}

test("manage standalone jurisdictions and working calendars and browse dates", async ({
  page,
}) => {
  await page.clock.install({ time: new Date("2027-12-15T00:00:00Z") });
  const api = await mockService(page);
  await page.goto("/views/jurisdictions");
  await expect(
    page.getByRole("heading", { name: "Jurisdictions", exact: true }),
  ).toBeVisible();
  await page
    .getByRole("button", { name: "New jurisdiction", exact: true })
    .click();
  await page.getByLabel("Name", { exact: true }).fill("National fixture");
  await page.getByLabel("Code", { exact: true }).fill("TEST");
  await page.getByLabel("Type", { exact: true }).selectOption("federal");
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(
    page.getByRole("cell", { name: "National fixture", exact: true }),
  ).toBeVisible();
  await page.getByRole("link", { name: "Calendars", exact: true }).click();
  await page.getByRole("button", { name: "New calendar", exact: true }).click();
  await page.getByLabel("Name", { exact: true }).fill("Workshop");
  await page
    .getByLabel("Primary jurisdiction")
    .selectOption({ label: "National fixture" });
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(
    page.getByRole("cell", { name: "Workshop", exact: true }),
  ).toBeVisible();
  expect(api.records.calendars[0].workingDays).toBe(31);
  expect(JSON.stringify(api.records)).not.toMatch(
    /organizationId|organisationId|siteId/,
  );
  await page
    .getByRole("button", { name: "View Workshop", exact: true })
    .click();
  await expect(
    page.getByRole("heading", { name: "December 2027", exact: true }),
  ).toBeVisible();
  await expect(
    page.getByText("Fixture holiday", { exact: true }).first(),
  ).toBeVisible();
  await page.getByRole("button", { name: "Year view", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "January", exact: true }),
  ).toBeVisible();
});

test("lunar and custom rule editors retain complete calculation functionality", async ({
  page,
}) => {
  const api = await mockService(page);
  await page.goto("/views/holiday-definitions");
  await page
    .getByRole("button", { name: "New definition", exact: true })
    .click();
  await page.getByLabel("Name", { exact: true }).fill("Lunar fixture");
  await page
    .getByLabel("Calculation method", { exact: true })
    .selectOption("lunar");
  await page
    .getByLabel("Lunar calendar", { exact: true })
    .selectOption("Chinese");
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await page
    .getByRole("button", { name: "Preview Lunar fixture", exact: true })
    .click();
  await page.getByLabel("Years", { exact: true }).fill("2026,2027");
  await page
    .getByRole("button", { name: "Calculate preview", exact: true })
    .click();
  await expect(
    page.getByRole("cell", { name: "2026-02-17", exact: true }).first(),
  ).toBeVisible();
  await page
    .getByRole("button", { name: "Close preview", exact: true })
    .click();
  await page
    .getByRole("button", { name: "New definition", exact: true })
    .click();
  await page.getByLabel("Name", { exact: true }).fill("Custom fixture");
  await page
    .getByLabel("Calculation method", { exact: true })
    .selectOption("custom");
  const rules = {
    ruleType: "Composite",
    compositeOperation: "AVERAGE",
    subRules: [
      { name: "first", formula: "1/1 + 1" },
      { name: "second", formula: "1/1 + 3" },
    ],
  };
  await page
    .getByLabel("Custom rules JSON", { exact: true })
    .fill(JSON.stringify(rules));
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(
    page.getByRole("cell", { name: "Custom fixture", exact: true }),
  ).toBeVisible();
  expect(api.records["holiday-definitions"][1].rule.rules).toEqual(rules);
});

test("stale edits retain input and shell commands use the bundled SDK actions", async ({
  page,
}) => {
  const api = await mockService(page);
  api.records.jurisdictions.push({
    id: "national",
    name: "National fixture",
    code: "TEST",
    type: "federal",
    defaultTimeZone: "Australia/Brisbane",
    parentJurisdictionId: null,
    isActive: true,
    version: 1,
  });
  await page.goto("/views/jurisdictions");
  await page
    .getByRole("button", { name: "Edit National fixture", exact: true })
    .click();
  await page.getByLabel("Name", { exact: true }).fill("Unsaved correction");
  api.conflict();
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(page.getByRole("alert")).toContainText("Another editor");
  await expect(page.getByLabel("Name", { exact: true })).toHaveValue(
    "Unsaved correction",
  );
  await page.getByRole("button", { name: "Cancel", exact: true }).click();
  await page.waitForFunction(
    () => document.documentElement.dataset.widgetReady === "true",
  );
  await page.evaluate(() =>
    window.postMessage(
      {
        protocolVersion: 1,
        type: "command",
        commandId: "new-jurisdiction",
        requestId: "fixture-command",
      },
      window.location.origin,
    ),
  );
  await expect(page.getByRole("dialog")).toBeVisible();
  await expect(page.getByLabel("Name", { exact: true })).toHaveValue("");
});

test("loading empty failure retry and validation feedback remain recoverable", async ({
  page,
}) => {
  await mockService(page);
  let release!: () => void;
  const gate = new Promise<void>((resolve) => {
    release = resolve;
  });
  let mode = "loading";
  await page.route("**/api/jurisdictions?**", async (route) => {
    if (mode === "loading") await gate;
    if (mode === "failed")
      return route.fulfill({
        status: 503,
        json: { title: "Fixture service unavailable", code: "unavailable" },
      });
    return route.fulfill({
      json: { items: [], total: 0, page: 1, pageSize: 20 },
    });
  });
  await page.goto("/views/jurisdictions");
  await expect(page.getByRole("status")).toHaveText("Loading records…");
  mode = "empty";
  release();
  await expect(
    page.getByRole("heading", { name: "No records found", exact: true }),
  ).toBeVisible();
  await expect(
    page.getByRole("button", { name: "New jurisdiction", exact: true }),
  ).toBeVisible();
  mode = "failed";
  await page.getByRole("button", { name: "Refresh", exact: true }).click();
  await expect(page.getByRole("alert")).toContainText(
    "Fixture service unavailable",
  );
  mode = "empty";
  await page.getByRole("button", { name: "Refresh", exact: true }).click();
  await expect(page.getByRole("alert")).toHaveCount(0);
  await page
    .getByRole("button", { name: "New jurisdiction", exact: true })
    .click();
  await page.getByLabel("Name", { exact: true }).fill("Keep this");
  await page.getByLabel("Code", { exact: true }).fill("KEEP");
  await page.route("**/api/jurisdictions", (route) =>
    route.fulfill({
      status: 400,
      json: {
        title: "Fixture invalid jurisdiction",
        code: "validation_failed",
      },
    }),
  );
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(page.getByRole("alert")).toContainText(
    "Fixture invalid jurisdiction",
  );
  await expect(page.getByLabel("Name", { exact: true })).toHaveValue(
    "Keep this",
  );
});

test("date-only positions remain correct from foreign browser time zones", async ({
  browser,
}) => {
  const context = await browser.newContext({ timezoneId: "Pacific/Honolulu" });
  const page = await context.newPage();
  try {
    const api = await mockService(page);
    api.records.calendars.push({
      id: "workshop",
      name: "Workshop",
      timeZone: "Australia/Brisbane",
      workingDayStart: 8,
      workingDayEnd: 17,
      isActive: true,
      version: 1,
    });
    await page.route("**/api/calendars/workshop/dates?**", (route) =>
      route.fulfill({
        json: {
          calendar: api.records.calendars[0],
          items: [
            {
              date: "2027-01-01",
              isWorkingDay: false,
              holidays: [
                {
                  name: "New year fixture",
                  calculatedDate: "2027-01-01",
                  observedDate: "2027-01-01",
                },
              ],
            },
          ],
          conflicts: [],
        },
      }),
    );
    await page.goto("/views/calendars");
    await page
      .getByRole("button", { name: "View Workshop", exact: true })
      .click();
    await page.getByLabel("Year", { exact: true }).fill("2027");
    await page.getByLabel("Month", { exact: true }).selectOption("1");
    await expect(page.locator('.day[aria-label="2027-01-01"]')).toContainText(
      "New year fixture",
    );
    expect(
      await page
        .locator('.day[aria-label="2027-01-01"]')
        .evaluate((element) =>
          [...element.parentElement!.children].indexOf(element),
        ),
    ).toBe(11); // seven headers + four Mon-first blanks = Friday.
  } finally {
    await context.close();
  }
});

test("independent presentations retain selection period filters and unsaved editors", async ({
  page,
  context,
}) => {
  const second = await context.newPage();
  for (const current of [page, second]) {
    const api = await mockService(current);
    api.records.calendars.push(
      ...["Workshop", "Other"].map((name, index) => ({
        id: `calendar-${index}`,
        name,
        timeZone: "Australia/Brisbane",
        workingDayStart: 8,
        workingDayEnd: 17,
        isActive: true,
        version: 1,
      })),
    );
    await current.goto("/views/calendars");
  }
  await page
    .getByRole("button", { name: "View Workshop", exact: true })
    .click();
  await page.getByLabel("Year", { exact: true }).fill("2027");
  await page.getByLabel("Month", { exact: true }).selectOption("12");
  await page.getByRole("button", { name: "Year view", exact: true }).click();
  await second.getByRole("button", { name: "View Other", exact: true }).click();
  await second.getByLabel("Year", { exact: true }).fill("2028");
  await second.getByLabel("Month", { exact: true }).selectOption("3");
  await page.getByLabel("Search", { exact: true }).fill("Workshop");
  await page.getByRole("button", { name: "New calendar", exact: true }).click();
  await page.getByLabel("Name", { exact: true }).fill("Unsaved");
  await expect(
    second.getByLabel("Displayed calendar", { exact: true }),
  ).toHaveValue("calendar-1");
  await expect(
    second.getByRole("heading", { name: "March 2028", exact: true }),
  ).toBeVisible();
  await expect(second.getByLabel("Search", { exact: true })).toHaveValue("");
  await expect(second.getByRole("dialog")).toHaveCount(0);
});

test("calendar holiday filters carry calendar type and date range to the service", async ({
  page,
}) => {
  const api = await mockService(page);
  api.records.calendars.push({ id: "workshop", name: "Workshop" });
  await page.goto("/views/calendar-holidays");
  await page
    .getByLabel("Filter calendar", { exact: true })
    .selectOption("workshop");
  await page
    .getByLabel("Filter holiday type", { exact: true })
    .selectOption("bankHoliday");
  await page.getByLabel("Filter from date", { exact: true }).fill("2027-12-24");
  const response = page.waitForRequest(
    (request) =>
      request.url().includes("/api/calendar-holidays?") &&
      request.url().includes("to=2027-12-26"),
  );
  await page.getByLabel("Filter to date", { exact: true }).fill("2027-12-26");
  const url = new URL((await response).url());
  expect(url.searchParams.get("calendarId")).toBe("workshop");
  expect(url.searchParams.get("holidayType")).toBe("bankHoliday");
  expect(url.searchParams.get("from")).toBe("2027-12-24");
});

test("bundled bridge authenticates the real parent window and correlates every declared command", async ({
  page,
}) => {
  const parentOrigin = "http://127.0.0.1:5186";
  const widgetOrigin = "http://localhost:5184";
  await mockService(page, parentOrigin);
  const server = createServer((request, response) => {
    response.writeHead(200, { "content-type": "text/html" });
    response.end(
      request.url === "/sender"
        ? `<!doctype html><script>addEventListener('message',()=>parent.frames[0].postMessage({protocolVersion:1,type:'command',commandId:'new-jurisdiction',requestId:'wrong-source'},'${widgetOrigin}'));</script>`
        : `<!doctype html><title>Bridge parent</title><iframe title="Calendar" src="${widgetOrigin}/views/jurisdictions"></iframe><iframe title="Untrusted sibling" src="${parentOrigin}/sender"></iframe><iframe title="Unrelated Calendar" src="${widgetOrigin}/views/calendars"></iframe><script>window.acks=[];addEventListener('message',e=>{if(e.data.type==='command-ack')window.acks.push(e.data)});</script>`,
    );
  });
  await new Promise<void>((resolve) =>
    server.listen(5186, "127.0.0.1", resolve),
  );
  try {
    await page.goto(`${parentOrigin}/`);
    const frame = page.frameLocator('iframe[title="Calendar"]');
    await frame.locator('html[data-widget-ready="true"]').waitFor();
    const unrelated = page.frameLocator('iframe[title="Unrelated Calendar"]');
    await unrelated.locator('html[data-widget-ready="true"]').waitFor();
    await unrelated
      .getByLabel("Search", { exact: true })
      .fill("Other presentation");
    await unrelated
      .getByRole("button", { name: "New calendar", exact: true })
      .click();
    await unrelated.getByLabel("Name", { exact: true }).fill("Keep draft");
    const send = async (commandId: string) =>
      page.evaluate(
        ({ commandId, widgetOrigin }) =>
          new Promise((resolve) => {
            const requestId = crypto.randomUUID();
            const target = document.querySelector("iframe")!.contentWindow!;
            const timer = setTimeout(
              () => resolve({ status: "timeout" }),
              3000,
            );
            const receive = (event: MessageEvent) => {
              if (
                event.source === target &&
                event.origin === widgetOrigin &&
                event.data.requestId === requestId
              ) {
                clearTimeout(timer);
                removeEventListener("message", receive);
                resolve(event.data);
              }
            };
            addEventListener("message", receive);
            target.postMessage(
              { protocolVersion: 1, type: "command", commandId, requestId },
              widgetOrigin,
            );
          }),
        { commandId, widgetOrigin },
      );
    await page
      .locator('iframe[title="Untrusted sibling"]')
      .evaluate((element: HTMLIFrameElement) =>
        element.contentWindow!.postMessage("send", "http://127.0.0.1:5186"),
      );
    await frame
      .locator("html")
      .evaluate(() =>
        window.postMessage(
          {
            protocolVersion: 1,
            type: "command",
            commandId: "new-jurisdiction",
            requestId: "wrong-origin",
          },
          location.origin,
        ),
      );
    expect(await send("unknown")).toMatchObject({ status: "rejected" });
    await expect(frame.getByRole("dialog")).toHaveCount(0);
    const creates = [
      "new-calendar",
      "new-jurisdiction",
      "new-definition",
      "new-holiday",
    ];
    for (const command of creates) {
      expect(await send(command)).toMatchObject({ status: "completed" });
      await expect(frame.getByRole("dialog")).toBeVisible();
      await frame.getByRole("button", { name: "Cancel", exact: true }).click();
    }
    for (const command of [
      "refresh-calendars",
      "refresh-jurisdictions",
      "refresh-definitions",
      "refresh-holidays",
    ])
      expect(await send(command)).toMatchObject({ status: "completed" });
    expect(await send("generate-holidays")).toMatchObject({
      status: "completed",
    });
    await expect(
      frame.getByRole("dialog", { name: "Generate holidays", exact: true }),
    ).toBeVisible();
    const ackIds = await page.evaluate(() =>
      (window as any).acks.map((ack: any) => ack.requestId),
    );
    expect(ackIds).not.toContain("wrong-source");
    expect(ackIds).not.toContain("wrong-origin");
    await expect(unrelated.getByLabel("Name", { exact: true })).toHaveValue(
      "Keep draft",
    );
    await expect(unrelated.getByLabel("Search", { exact: true })).toHaveValue(
      "Other presentation",
    );
  } finally {
    await new Promise<void>((resolve, reject) =>
      server.close((error) => (error ? reject(error) : resolve())),
    );
  }
});
