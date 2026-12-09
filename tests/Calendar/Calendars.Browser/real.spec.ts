import { test, expect } from "../../../src/Platform/Shell/node_modules/@playwright/test";

test("complete calendar workflows use the real backend and retain full calculation features", async ({
  page,
  request,
}) => {
  // QA 4/5: compare the actual UI preview with the same public capability.
  const comparePreview = async (name: string, years: number[]) => {
    const definitions = await (await request.get("/api/holiday-definitions")).json();
    const definition = definitions.items.find((item: any) => item.name === name);
    expect(definition).toBeDefined();
    const response = await request.post("/api/holiday-definitions/preview", {
      data: { name, rule: definition.rule, years, substituteRule: "noSubstitute" },
    });
    expect(response.ok()).toBe(true);
    for (const item of (await response.json()).items) {
      await expect(page.getByRole("cell", { name: item.calculatedDate, exact: true }).first()).toBeVisible();
      await expect(page.getByRole("cell", { name: item.observedDate, exact: true }).first()).toBeVisible();
    }
  };
  await page.goto("/views/jurisdictions");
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
  await page
    .getByRole("link", { name: "Holiday definitions", exact: true })
    .click();
  await page
    .getByRole("button", { name: "New definition", exact: true })
    .click();
  await page.getByLabel("Name", { exact: true }).fill("Christmas fixture");
  await page.getByLabel("Month", { exact: true }).fill("12");
  await page.getByLabel("Day", { exact: true }).fill("25");
  await page
    .getByRole("button", { name: "Add observation rule", exact: true })
    .click();
  await page.getByLabel("Jurisdiction", { exact: true }).selectOption({ label: "National fixture" });
  await page
    .getByLabel("Substitute rule", { exact: true })
    .selectOption("moveToMonday");
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(
    page.getByRole("cell", { name: "Christmas fixture", exact: true }),
  ).toBeVisible();
  await page
    .getByRole("button", { name: "Generate holidays", exact: true })
    .click();
  await page.getByLabel("Generation year", { exact: true }).fill("2027");
  await page.getByRole("button", { name: "Generate", exact: true }).click();
  await expect(
    page.getByRole("cell", { name: "2027-12-25", exact: true }),
  ).toBeVisible();
  await expect(
    page.getByRole("cell", { name: "2027-12-27 (substitute)", exact: true }),
  ).toBeVisible();
  await page
    .getByRole("button", { name: "Close generation", exact: true })
    .click();
  await page
    .getByRole("button", { name: "New definition", exact: true })
    .click();
  await page.getByLabel("Name", { exact: true }).fill("Lunar fixture");
  await page
    .getByLabel("Calculation method", { exact: true })
    .selectOption("lunar");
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
  await expect(
    page.getByRole("cell", { name: "2027-02-06", exact: true }).first(),
  ).toBeVisible();
  await comparePreview("Lunar fixture", [2026, 2027]);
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
  await page.getByLabel("Custom rules JSON", { exact: true }).fill(
    JSON.stringify({
      ruleType: "Composite",
      compositeOperation: "AVERAGE",
      subRules: [
        { name: "first", formula: "1/1 + 1" },
        { name: "second", formula: "1/1 + 3" },
      ],
    }),
  );
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await page
    .getByRole("button", { name: "Preview Custom fixture", exact: true })
    .click();
  await page.getByLabel("Years", { exact: true }).fill("2026");
  await page
    .getByRole("button", { name: "Calculate preview", exact: true })
    .click();
  await expect(
    page.getByRole("cell", { name: "2026-01-03", exact: true }).first(),
  ).toBeVisible();
  await comparePreview("Custom fixture", [2026]);
  await page
    .getByRole("button", { name: "Close preview", exact: true })
    .click();
  await page.getByRole("link", { name: "Calendars", exact: true }).click();
  await page.getByRole("button", { name: "New calendar", exact: true }).click();
  await page.getByLabel("Name", { exact: true }).fill("Workshop");
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await page
    .getByRole("button", { name: "View Workshop", exact: true })
    .click();
  await page.getByLabel("Year", { exact: true }).fill("2027");
  await page.getByLabel("Month", { exact: true }).selectOption("12");
  await expect(
    page.getByRole("heading", { name: "December 2027", exact: true }),
  ).toBeVisible();
  await expect(page.locator(".calendar-panel")).toContainText(
    "Australia/Brisbane",
  );
  await expect(page.locator(".calendar-panel")).toContainText(
    "Working days Monday, Tuesday, Wednesday, Thursday, Friday",
  );
  await expect(page.locator(".calendar-panel")).toContainText(
    "Working hours 8:00–17:00",
  );
  await expect(page.locator('.day[aria-label="2027-12-27"]')).toContainText(
    "Christmas fixture",
  );
  await expect(page.locator('.day[aria-label="2027-12-27"]')).not.toHaveClass(
    /working/,
  );
  await expect(page.locator('.day[aria-label="2027-12-28"]')).toHaveClass(
    /working/,
  );
  await page
    .getByRole("link", { name: "Calendar holidays", exact: true })
    .click();
  await page.getByRole("button", { name: "New holiday", exact: true }).click();
  await page.getByLabel("Name", { exact: true }).fill("Annual shutdown");
  await page.getByLabel("Date", { exact: true }).fill("2026-12-24");
  await page.getByLabel("Repeats annually", { exact: true }).check();
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(
    page.getByRole("cell", { name: "Annual shutdown", exact: true }),
  ).toBeVisible();
  await page.getByRole("link", { name: "Calendars", exact: true }).click();
  await page
    .getByRole("button", { name: "View Workshop", exact: true })
    .click();
  await expect(page.locator('.day[aria-label="2027-12-24"]')).toContainText(
    "Annual shutdown",
  );
  // QA 9: every displayed December day agrees with the real API, including
  // working-day classification and all names, before and after changing view.
  const savedCalendars = await (await request.get("/api/calendars")).json();
  const workshop = savedCalendars.items.find((item: any) => item.name === "Workshop");
  const response = await request.get(`/api/calendars/${workshop.id}/dates?from=2027-12-01&to=2027-12-31`);
  expect(response.ok()).toBe(true);
  const december = (await response.json()).items;
  const compareDecember = async () => {
    for (const day of december) {
      const cell = page.locator(`.day[aria-label="${day.date}"]`);
      await expect(cell).toHaveCount(1);
      if (day.isWorkingDay) await expect(cell).toHaveClass(/working/);
      else await expect(cell).not.toHaveClass(/working/);
      for (const holiday of day.holidays) await expect(cell).toContainText(holiday.name);
    }
  };
  await compareDecember();
  await page.getByRole("button", { name: "Year view", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "January", exact: true }),
  ).toBeVisible();
  await expect(page.locator('.day[aria-label="2027-12-24"]')).toContainText(
    "Annual shutdown",
  );
  await compareDecember();
  await page.getByRole("button", { name: "Date range", exact: true }).click();
  await page.getByLabel("From date", { exact: true }).fill("2027-12-24");
  await page.getByLabel("To date", { exact: true }).fill("2027-12-28");
  await expect(
    page
      .getByRole("row")
      .filter({
        has: page.getByRole("cell", { name: "2027-12-24", exact: true }),
      }),
  ).toContainText("Annual shutdown");
  const holidays = await (await request.get("/api/calendar-holidays")).json();
  expect(holidays.total).toBe(1); // Preview/generation must not persist generated occurrences.
  await page.screenshot({
    path: `${test.info().outputDir}/calendar-range.png`,
    fullPage: true,
  });
});

test("real shared catalogs support independent presentations and date-only calendars in foreign time zones", async ({
  browser,
  request,
}) => {
  const create = async (resource: string, value: unknown) => {
    const response = await request.post(`/api/${resource}`, { data: value });
    expect(response.ok(), await response.text()).toBe(true);
    return response.json();
  };
  const jurisdiction = await create("jurisdictions", {
    name: "Isolated jurisdiction",
    code: `I-${crypto.randomUUID()}`,
    type: "federal",
    defaultTimeZone: "Australia/Brisbane",
    isActive: true,
  });
  const calendars = [];
  for (const [name, timeZone] of [
    ["Workshop isolated", "Australia/Brisbane"],
    ["Other isolated", "America/Los_Angeles"],
  ]) {
    const calendar = await create("calendars", {
      name,
      primaryJurisdictionId: jurisdiction.id,
      timeZone,
      workingDays: 31,
      workingDayStart: 8,
      workingDayEnd: 17,
      isActive: true,
    });
    calendars.push(calendar);
    await create("calendar-holidays", {
      name: "New year isolated",
      calendarId: calendar.id,
      date: "2027-01-01",
      holidayType: "custom",
      isRecurring: false,
      isActive: true,
    });
  }
  const contexts = await Promise.all(
    ["Pacific/Honolulu", "Asia/Tokyo"].map((timezoneId) =>
      browser.newContext({ timezoneId }),
    ),
  );
  try {
    const pages = await Promise.all(
      contexts.map((context) => context.newPage()),
    );
    for (let index = 0; index < 2; index++) {
      const page = pages[index];
      await page.goto("http://localhost:5185/views/calendars");
      await page
        .getByRole("button", {
          name: `View ${calendars[index].name}`,
          exact: true,
        })
        .click();
      await page.getByLabel("Year", { exact: true }).fill("2027");
      await page.getByLabel("Month", { exact: true }).selectOption("1");
      await expect(page.locator('.day[aria-label="2027-01-01"]')).toContainText(
        "New year isolated",
      );
      expect(
        await page
          .locator('.day[aria-label="2027-01-01"]')
          .evaluate((element) =>
            [...element.parentElement!.children].indexOf(element),
          ),
      ).toBe(11);
    }
    const [first, second] = pages;
    await first.getByLabel("Month", { exact: true }).selectOption("12");
    await first.getByRole("button", { name: "Year view", exact: true }).click();
    await second.getByLabel("Year", { exact: true }).fill("2028");
    await second.getByLabel("Month", { exact: true }).selectOption("3");
    await first.getByLabel("Search", { exact: true }).fill("Workshop isolated");
    await first
      .getByRole("button", { name: "New calendar", exact: true })
      .click();
    await first.getByLabel("Name", { exact: true }).fill("Unsaved isolated");
    await expect(
      second.getByLabel("Displayed calendar", { exact: true }),
    ).toHaveValue(calendars[1].id);
    await expect(
      second.getByRole("heading", { name: "March 2028", exact: true }),
    ).toBeVisible();
    await expect(second.getByLabel("Search", { exact: true })).toHaveValue("");
    await expect(second.getByRole("dialog")).toHaveCount(0);
    const independent = await request.post("/api/holiday-definitions/preview", {
      data: {
        name: "Headless",
        rule: { kind: "fixed", month: 12, day: 25 },
        years: [2027],
        substituteRule: "noSubstitute",
      },
    });
    expect(independent.ok()).toBe(true);
    expect((await independent.json()).items[0].calculatedDate).toBe(
      "2027-12-25",
    );
    await expect(first.getByLabel("Name", { exact: true })).toHaveValue(
      "Unsaved isolated",
    );
  } finally {
    await Promise.all(contexts.map((context) => context.close()));
  }
});
