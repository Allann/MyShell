import {
  test,
  expect,
  type Page,
} from "../../../src/Platform/Shell/node_modules/@playwright/test";
import { spawn, execFileSync, type ChildProcess } from "node:child_process";
import { join, resolve, relative, isAbsolute } from "node:path";
import { mkdir, cp, readFile, writeFile, rm } from "node:fs/promises";
import { randomUUID, createHash } from "node:crypto";

test("real shell installs full Calendar beside calculator, bridges commands, restarts durable data and removes active views", async ({
  page,
  browser,
}) => {
  const root = resolve("../../..");
  const prefix = `myshell-calendar-${randomUUID().replaceAll("-", "")}`;
  const directory = join(root, "artifacts", prefix);
  const approved = join(directory, "approved");
  const prepared = resolve(
    root,
    process.env.CALENDAR_PREPARED ?? "artifacts/calendar-qa-prepared",
  );
  const podman = join(process.env.LOCALAPPDATA!, "Programs/Podman/podman.exe");
  const cli = (...args: string[]) =>
    execFileSync(podman, ["--connection", "myshell-spike", ...args], {
      encoding: "utf8",
      timeout: 90_000,
      windowsHide: true,
    });
  const safeRemove = async (path: string) => {
    const child = relative(directory, resolve(path));
    if (!child || child.startsWith("..") || isAbsolute(child))
      throw new Error("Refusing deletion outside this test directory");
    await rm(path, { recursive: true, force: true });
  };
  const volumes = new Set<string>();
  let runtime: ChildProcess | undefined;
  let output = "";
  const snapshot = () =>
    page.evaluate(async () => {
      const response = await fetch("/api/snapshot", {
        headers: {
          Authorization: `Bearer ${sessionStorage.getItem("shell-token")}`,
        },
      });
      if (!response.ok) throw new Error(`snapshot ${response.status}`);
      return response.json();
    });
  const install = async (widget: string) => {
    const source = join(prepared, "releases", widget);
    const declaration = JSON.parse(
      await readFile(join(source, "release.json"), "utf8"),
    );
    const archive = await readFile(join(source, "image.tar"));
    expect(createHash("sha256").update(archive).digest("hex")).toBe(
      declaration.sha256.toLowerCase(),
    );
    await cp(source, join(approved, widget), { recursive: true });
    return declaration;
  };
  async function calculate() {
    await page
      .getByRole("navigation", { name: "Widgets" })
      .getByRole("button", { name: "Calculator", exact: true })
      .click();
    const frame = page.frameLocator('iframe[title="Calculator"]');
    for (const key of ["C", "7", "×", "8", "="])
      await frame.getByRole("button", { name: key, exact: true }).click();
    await expect(frame.getByRole("status")).toHaveText("56");
  }
  await mkdir(approved, { recursive: true });
  try {
    const port = 18443;
    const origin = `https://shell.dev.localhost:${port}`;
    const token = randomUUID();
    runtime = spawn(
      "dotnet",
      [
        join(root, "src/Runtime/Runtime/bin/Debug/net10.0/Runtime.dll"),
        "--Shell:Origin",
        origin,
        "--Shell:Port",
        String(port),
        "--Shell:Token",
        token,
        "--Shell:ApprovedFolder",
        approved,
        "--Shell:CacheFolder",
        join(directory, "cache"),
        "--Shell:StaticFiles",
        join(root, "src/Platform/Shell/dist"),
        "--Shell:ResourcePrefix",
        prefix,
        "--Shell:Connection",
        "myshell-spike",
      ],
      { cwd: root, windowsHide: true, stdio: ["ignore", "pipe", "pipe"] },
    );
    runtime.stdout?.on("data", (chunk) => {
      output += chunk;
    });
    runtime.stderr?.on("data", (chunk) => {
      output += chunk;
    });
    await expect(async () => {
      await page.goto(`${origin}/#token=${token}`, { timeout: 2500 });
      await expect(
        page.getByText("No widgets installed", { exact: true }),
      ).toBeVisible();
    }).toPass({ timeout: 30_000, intervals: [250, 500, 1000] });
    await install("calculator");
    await expect(
      page
        .getByRole("navigation", { name: "Widgets" })
        .getByRole("button", { name: "Calculator", exact: true }),
    ).toBeEnabled({ timeout: 60_000 });
    await calculate();
    const release = await install("calendars");
    expect(release.hosting.containerPort).toBe(8090);
    expect(release.manifest.views.map((view: any) => view.id)).toEqual([
      "calendars",
      "jurisdictions",
      "holiday-definitions",
      "calendar-holidays",
    ]);
    const nav = page.getByRole("navigation", { name: "Widgets" });
    await expect(
      nav.getByRole("button", { name: "Calendars", exact: true }),
    ).toBeEnabled({ timeout: 60_000 });
    const installed = await snapshot();
    const calendar = installed.widgets.find(
      (widget: any) => widget.manifest?.id === "calendars",
    );
    const calculator = installed.widgets.find(
      (widget: any) => widget.manifest?.id === "calculator",
    );
    expect(calendar.origin).not.toBe(calculator.origin);
    // The embedded pages above load only because the shell signed in; a browser without its session is refused.
    const stranger = await browser.newContext();
    const strangersPage = await stranger.newPage();
    const refused = strangersPage.waitForResponse(`${calendar.origin}/`);
    // Chrome reports an empty 401 as a failed navigation.
    await strangersPage.goto(calendar.origin).catch(() => {});
    expect((await refused).status()).toBe(401);
    await stranger.close();
    const inspected = JSON.parse(cli("inspect", calendar.container))[0];
    for (const mount of inspected.Mounts ?? [])
      if (mount.Type === "volume") volumes.add(mount.Name);
    await page
      .getByRole("button", { name: "Developer tools", exact: true })
      .click();
    const tools = page.getByRole("complementary", { name: "Developer tools" });
    await tools.getByText("Raw manifest", { exact: true }).last().click();
    await expect(tools).toContainText("holiday-definitions");
    await expect(tools).toContainText("new-holiday");
    await page.evaluate(() => {
      (window as any).calendarAcks = [];
      addEventListener("message", (event) => {
        if (event.data?.type === "command-ack")
          (window as any).calendarAcks.push(event.data);
      });
    });
    for (const view of release.manifest.views) {
      await nav.getByRole("button", { name: view.title, exact: true }).click();
      const frame = page.frameLocator(`iframe[title="${view.title}"]`);
      await frame.locator('html[data-widget-ready="true"]').waitFor();
      for (const command of view.commands) {
        await page
          .getByRole("button", { name: command.title, exact: true })
          .click();
        await page.locator("iframe").scrollIntoViewIfNeeded();
        if (command.id.startsWith("new-")) {
          await expect(frame.getByRole("dialog")).toBeVisible();
          await frame
            .getByRole("button", { name: "Cancel", exact: true })
            .click();
        }
        if (command.id === "generate-holidays") {
          await expect(
            frame.getByRole("dialog", {
              name: "Generate holidays",
              exact: true,
            }),
          ).toBeVisible();
          await frame
            .getByRole("button", { name: "Close generation", exact: true })
            .click();
        }
      }
    }
    const declared = release.manifest.views.flatMap((view: any) => view.commands).length;
    await expect
      .poll(() => page.evaluate(() => (window as any).calendarAcks.length))
      .toBe(declared);
    const acks = await page.evaluate(() => (window as any).calendarAcks);
    expect(acks.every((ack: any) => ack.status === "completed")).toBe(true);
    expect(new Set(acks.map((ack: any) => ack.requestId)).size).toBe(declared);
    await nav
      .getByRole("button", { name: "Jurisdictions", exact: true })
      .click();
    let frame = page.frameLocator('iframe[title="Jurisdictions"]');
    await frame
      .getByRole("button", { name: "New jurisdiction", exact: true })
      .click();
    await frame.getByLabel("Name", { exact: true }).fill("Durable fixture");
    await frame.getByLabel("Code", { exact: true }).fill("DURABLE");
    await frame.getByRole("button", { name: "Save", exact: true }).click();
    await expect(
      frame.getByRole("cell", { name: "Durable fixture", exact: true }),
    ).toBeVisible();
    // QA 12: use the installed widget's actual capabilities and persist every
    // record family (observation rules are embedded in the definition).
    const api = async (path: string, data?: unknown) => {
      const result = await frame.locator("html").evaluate(async (_, input) => {
        const response = await fetch(input.path, input.data === undefined ? {} : {
          method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(input.data),
        });
        return { ok: response.ok, status: response.status, value: await response.json() };
      }, { path, data });
      expect(result.ok, `${path}: ${result.status} ${JSON.stringify(result.value)}`).toBe(true);
      return result.value;
    };
    const jurisdiction = (await api("/api/jurisdictions")).items[0];
    const workingCalendar = await api("/api/calendars", {
      name: "Restart workshop", primaryJurisdictionId: jurisdiction.id,
      timeZone: "Australia/Brisbane", workingDays: 31, workingDayStart: 8,
      workingDayEnd: 17, isActive: true,
    });
    await api("/api/holiday-definitions", {
      name: "Restart Christmas", rule: { kind: "fixed", month: 12, day: 25 },
      jurisdictionRules: [{ jurisdictionId: jurisdiction.id, isObserved: true, substituteRule: "moveToMonday" }], isActive: true,
    });
    await api("/api/calendar-holidays", {
      name: "Restart closure", calendarId: workingCalendar.id, date: "2027-12-24",
      holidayType: "custom", isRecurring: true, isActive: true,
    });
    // QA 9: the fresh installed Linux image must preserve the complete custom offset range.
    const offsetRule = { kind: "custom", rules: { ruleType: "Formula", formula: "1/1 + 800" } };
    const offsetDefinition = await api("/api/holiday-definitions", {
      name: "Long offset fixture", rule: offsetRule,
      jurisdictionRules: [{ jurisdictionId: jurisdiction.id, isObserved: true, substituteRule: "noSubstitute" }], isActive: true,
    });
    const offsetPreview = await api("/api/holiday-definitions/preview", {
      rule: offsetRule, years: [2025], substituteRule: "noSubstitute",
    });
    expect(offsetPreview.items[0].calculatedDate).toBe("2027-03-12");
    const offsetPath = `/api/calendars/${workingCalendar.id}/dates?from=2027-03-12&to=2027-03-12`;
    const offsetDates = await api(offsetPath);
    expect(offsetDates.items[0].holidays).toEqual(expect.arrayContaining([
      expect.objectContaining({ definitionId: offsetDefinition.id, year: 2025, calculatedDate: "2027-03-12", observedDate: "2027-03-12" }),
    ]));
    const paths = ["jurisdictions", "calendars", "holiday-definitions", "calendar-holidays"].map(resource => `/api/${resource}`);
    paths.push(offsetPath);
    paths.push(`/api/calendars/${workingCalendar.id}/dates?from=2027-12-01&to=2027-12-31`);
    const beforeRestart = await Promise.all(paths.map(path => api(path)));
    const generation = { jurisdictionId: jurisdiction.id, year: 2027 };
    const beforeGeneration = await api("/api/holiday-definitions/generate", generation);
    await page.screenshot({
      path: join(directory, "calendar-installed.png"),
      fullPage: true,
    });
    cli("stop", "--time", "1", calendar.container);
    await expect(
      page.getByRole("heading", { name: "Unavailable", exact: true }),
    ).toBeVisible({ timeout: 30_000 });
    await calculate();
    cli("start", calendar.container);
    await expect(
      nav.getByRole("button", { name: "Jurisdictions", exact: true }),
    ).toBeEnabled({ timeout: 30_000 });
    await nav
      .getByRole("button", { name: "Jurisdictions", exact: true })
      .click();
    frame = page.frameLocator('iframe[title="Jurisdictions"]');
    await expect(
      frame.getByRole("cell", { name: "Durable fixture", exact: true }),
    ).toBeVisible();
    expect(await Promise.all(paths.map(path => api(path)))).toEqual(beforeRestart);
    expect(await api("/api/holiday-definitions/generate", generation)).toEqual(beforeGeneration);
    await safeRemove(join(approved, "calendars"));
    await expect(
      page.getByRole("heading", { name: "Choose a widget", exact: true }),
    ).toBeVisible({ timeout: 15_000 });
    await expect(
      nav.getByRole("button", { name: "Calendars", exact: true }),
    ).toHaveCount(0);
    await calculate();
    await safeRemove(join(approved, "calculator"));
    await expect(
      page.getByText("No widgets installed", { exact: true }),
    ).toBeVisible({ timeout: 15_000 });
    await expect
      .poll(
        () =>
          cli(
            "ps",
            "--all",
            "--filter",
            `name=^${prefix}-i`,
            "--format",
            "{{.Names}}",
          ).trim(),
        { timeout: 30_000 },
      )
      .toBe("");
    await writeFile(
      join(directory, "evidence.json"),
      JSON.stringify(
        {
          release,
          calendarOrigin: calendar.origin,
          calculatorOrigin: calculator.origin,
          commands: acks,
          longOffset: { rule: offsetRule, preview: offsetPreview, dates: offsetDates },
          container: calendar.container,
          volumes: [...volumes],
        },
        null,
        2,
      ),
    );
  } finally {
    runtime?.kill();
    if (runtime && runtime.exitCode === null)
      await new Promise<void>((resolve) => {
        runtime!.once("exit", () => resolve());
        setTimeout(resolve, 5000);
      });
    const list = (...args: string[]) => {
      try {
        return cli(...args)
          .split("\n")
          .map((line) => line.trim())
          .filter(Boolean);
      } catch {
        return [];
      }
    };
    for (const container of list(
      "ps",
      "--all",
      "--filter",
      `name=^${prefix}-i`,
      "--format",
      "{{.Names}}",
    )) {
      const value = JSON.parse(cli("inspect", container))[0];
      for (const mount of value.Mounts ?? [])
        if (mount.Type === "volume") volumes.add(mount.Name);
      cli("rm", "--force", "--ignore", container);
    }
    for (const image of list(
      "images",
      "--filter",
      `reference=localhost/${prefix}-i*:installed`,
      "--format",
      "{{.Repository}}:{{.Tag}}",
    ))
      cli("rmi", "--ignore", image);
    for (const volume of volumes) {
      try {
        cli("volume", "rm", volume);
      } catch {
        /* It may already have been removed with its container. */
      }
    }
    await writeFile(join(directory, "runtime.log"), output);
  }
});
